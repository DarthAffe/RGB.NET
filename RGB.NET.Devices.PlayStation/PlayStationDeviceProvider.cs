using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for Sony PlayStation controllers.
/// </summary>
/// <remarks>
/// <para>
/// The controllers are found through their HID-definitions, see <see cref="PlayStationDeviceProviderOptions.DeviceDefinitions"/>, connected by USB or bluetooth.
/// They are written directly, no driver or tool is needed.
/// </para>
/// <para>
/// Only the lighting is written, rumble and the triggers stay with games and Steam.
/// Over bluetooth writing it changes the input reports, which can break the inputs of games using DirectInput, see <see cref="PlayStationDeviceProviderOptions.IsBluetoothEnabled"/>.
/// The controllers can be written by more than one application, the last report wins.
/// A controller another application opened exclusively, like DS4Windows in exclusive mode, is logged and tried again with growing delays.
/// </para>
/// </remarks>
public sealed class PlayStationDeviceProvider : RGBDeviceProvider<PlayStationDeviceProviderOptions, PlayStationDeviceDescriptor>
{
    #region Constants

    // A lightbar does not need more, faster takes bandwidth from the inputs over bluetooth
    private static readonly TimeSpan MIN_UPDATE_INTERVAL = TimeSpan.FromSeconds(1.0 / 30.0);

    // The bluetooth reports are 78 bytes, the USB ones 32 (DualShock 4) and up to 64 (DualSense, written with 63)
    private const int BLUETOOTH_REPORT_LENGTH = 78;

    #endregion

    #region Properties & Fields

    /// <inheritdoc />
    /// <remarks>
    /// Released controllers are closed, so another application can open them exclusively. They keep the last colors until it sets them.
    /// </remarks>
    public override bool SupportsControlHandoff => true;

    /// <inheritdoc />
    /// <remarks>
    /// 30 updates per second.
    /// </remarks>
    protected override TimeSpan DefaultMinUpdateInterval => MIN_UPDATE_INTERVAL;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayStationDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public PlayStationDeviceProvider(PlayStationDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("PlayStation", options ?? new PlayStationDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// There is no service, every controller is opened by its device.
    /// </remarks>
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override IDeviceWatcher<PlayStationDeviceDescriptor> CreateWatcher()
        => new HidDeviceWatcher<PlayStationDeviceDescriptor, PlayStationControllerType>(Options.DeviceDefinitions, Describe,
                                                                                        new HidDeviceWatcherOptions<PlayStationControllerType> { TimeProvider = Options.TimeProvider, Logger = Logger });

    private IEnumerable<PlayStationDeviceDescriptor> Describe(HidDevice device, HidDeviceDefinition<PlayStationControllerType> definition)
    {
        // Opening reads the report lengths as well, asking for them on their own fails on some controllers
        int outputReportLength;
        using (HidStream stream = Open(device))
            outputReportLength = stream.Device.GetMaxOutputReportLength();

        PlayStationTransport transport = outputReportLength >= BLUETOOTH_REPORT_LENGTH ? PlayStationTransport.Bluetooth : PlayStationTransport.Usb;
        if ((transport == PlayStationTransport.Bluetooth) && !Options.IsBluetoothEnabled) return [];

        return [new PlayStationDeviceDescriptor(Name, definition, device, transport)];
    }

    // The watcher logs the exception and tries the controller again
    private static HidStream Open(HidDevice device)
    {
        try
        {
            return device.Open();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("The controller cannot be opened. Another application might use it exclusively, like DS4Windows or reWASD in exclusive mode.", ex);
        }
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(PlayStationDeviceDescriptor descriptor)
    {
        PlayStationUpdateQueue queue = CreateUpdateQueue(descriptor);
        return new PlayStationRGBDevice(descriptor, GetDeviceName(descriptor), queue);
    }

    private PlayStationUpdateQueue CreateUpdateQueue(PlayStationDeviceDescriptor descriptor)
    {
        PlayStationConnection connection = CreateConnection(descriptor);

        return descriptor.ControllerType == PlayStationControllerType.DualShock4
                   ? new DualShock4UpdateQueue(GetUpdateLoop(), connection, descriptor.Transport)
                   : new DualSenseUpdateQueue(GetUpdateLoop(), connection, descriptor.Transport);
    }

    private PlayStationConnection CreateConnection(PlayStationDeviceDescriptor descriptor) => new(descriptor.HidDevice, Logger, Name);

    /// <inheritdoc />
    /// <remarks>
    /// The controller gets a new connection, since the one it used is gone after a replug.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, PlayStationDeviceDescriptor descriptor)
    {
        if ((device is not PlayStationRGBDevice playStation)
         || (playStation.DeviceInfo.ControllerType != descriptor.ControllerType)
         || (playStation.DeviceInfo.Transport != descriptor.Transport))
            return false;

        playStation.Rebind(CreateConnection(descriptor));
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The controllers are opened again with the first write after the control is resumed.
    /// </remarks>
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        foreach (IRGBDevice device in Devices)
            ((PlayStationRGBDevice)device).CloseConnection();

        return ValueTask.CompletedTask;
    }

    #endregion
}

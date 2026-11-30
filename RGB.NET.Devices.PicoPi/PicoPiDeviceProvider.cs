// ReSharper disable MemberCanBePrivate.Global

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for PicoPi-devices.
/// </summary>
/// <remarks>
/// The devices are found through their HID-definitions, see <see cref="PicoPiDeviceProviderOptions.DeviceDefinitions"/>.
/// Every channel with leds is its own device. The channels of a Pico share an update loop, every Pico has its own.
/// </remarks>
// ReSharper disable once InconsistentNaming
public sealed class PicoPiDeviceProvider : RGBDeviceProvider<PicoPiDeviceProviderOptions, PicoPiDeviceDescriptor>
{
    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private readonly Lock _boardsLock = new();
    private readonly Dictionary<string, PicoPiBoard> _boards = [];
    private readonly List<PicoPiBoard> _boardsByGroup = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public PicoPiDeviceProvider(PicoPiDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, LocalHidDeviceList.Instance)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiDeviceProvider"/> class finding its devices in the specified device list.
    /// </summary>
    internal PicoPiDeviceProvider(PicoPiDeviceProviderOptions? options, ILoggerFactory? loggerFactory, IHidDeviceList deviceList)
        : base("PicoPi", options ?? new PicoPiDeviceProviderOptions(), loggerFactory)
    {
        this._deviceList = deviceList;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// There is no service, every Pico is opened by its devices.
    /// </remarks>
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override IDeviceWatcher<PicoPiDeviceDescriptor> CreateWatcher()
        => new HidDeviceWatcher<PicoPiDeviceDescriptor, PicoPiDeviceData>(_deviceList, Options.DeviceDefinitions, Describe, timeProvider: Options.TimeProvider, logger: Logger);

    private IEnumerable<PicoPiDeviceDescriptor> Describe(HidDevice device, HidDeviceDefinition<PicoPiDeviceData> definition)
    {
        PicoPiFirmwareInfo info;
        using (HidStream stream = PicoPiSDK.OpenStream(device))
            info = PicoPiSDK.ReadFirmwareInfo(stream, device.GetMaxInputReportLength());

        PicoPiConnection connection = new(device, info, GetBoard(info.Id), Options.UpdateMode);
        return [.. info.Channels.Where(c => c.ledCount > 0)
                       .Select(c => new PicoPiDeviceDescriptor(Name, definition, connection, c.channel, c.ledCount, c.pin))];
    }

    private PicoPiBoard GetBoard(string id)
    {
        lock (_boardsLock)
        {
            if (!_boards.TryGetValue(id, out PicoPiBoard? board))
            {
                // every Pico gets its own loop, group 0 isn't used
                board = new PicoPiBoard(_boardsByGroup.Count + 1);
                _boards.Add(id, board);
                _boardsByGroup.Add(board);
            }

            return board;
        }
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(PicoPiDeviceDescriptor descriptor)
    {
        PicoPiConnection connection = descriptor.Connection;
        PicoPiUpdateQueue queue = new(GetUpdateLoop(connection.Board.Group), connection, descriptor.Channel, descriptor.LedCount);

        return new PicoPiRGBDevice(descriptor, GetDeviceName(descriptor), queue);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device gets the connection of the new snapshot, since the stream it used is gone after a replug.
    /// Another model, firmware version or pin gets a new device, so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, PicoPiDeviceDescriptor descriptor)
    {
        if ((device is not PicoPiRGBDevice picoPi)
         || (picoPi.DeviceInfo.Model != descriptor.Model)
         || (picoPi.DeviceInfo.Version != descriptor.Version)
         || (picoPi.DeviceInfo.Pin != descriptor.Pin))
            return false;

        picoPi.Rebind(descriptor.Connection);
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The channels using bulk are sent with one transfer per pass.
    /// </remarks>
    protected override UpdateResult OnUpdatePassCompleted(int group)
    {
        PicoPiBoard? board;
        lock (_boardsLock)
            board = (group > 0) && (group <= _boardsByGroup.Count) ? _boardsByGroup[group - 1] : null;

        return board?.Flush() ?? UpdateResult.Ok;
    }

    #endregion
}

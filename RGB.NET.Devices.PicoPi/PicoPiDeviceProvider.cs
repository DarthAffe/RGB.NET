// ReSharper disable MemberCanBePrivate.Global

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.PicoPi.Protocol;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for PicoPi-devices.
/// </summary>
/// <remarks>
/// The devices are found through their HID-definitions, see <see cref="PicoPiDeviceProviderOptions.DeviceDefinitions"/>.
/// Every channel with leds is its own device. The channels of a Pico share an update-loop, every Pico has its own.
/// A Pico running firmware v1 is reported once and skipped, it has to be flashed with firmware v2.
/// </remarks>
// ReSharper disable once InconsistentNaming
public sealed class PicoPiDeviceProvider : RGBDeviceProvider<PicoPiDeviceProviderOptions, PicoPiDeviceDescriptor>
{
    #region Properties & Fields

    private readonly Lock _boardsLock = new();
    private readonly Dictionary<string, PicoPiBoard> _boards = [];
    private readonly List<PicoPiBoard> _boardsByGroup = [];
    private readonly HashSet<string> _outdated = [];
    private readonly HashSet<(string DevicePath, int Channel)> _tooManyLeds = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public PicoPiDeviceProvider(PicoPiDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("PicoPi", options ?? new PicoPiDeviceProviderOptions(), loggerFactory)
    { }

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
        => new HidDeviceWatcher<PicoPiDeviceDescriptor, object?>(Options.DeviceDefinitions, Describe,
                                                                 new HidDeviceWatcherOptions<object?> { TimeProvider = Options.TimeProvider, Logger = Logger });

    private IEnumerable<PicoPiDeviceDescriptor> Describe(HidDevice device, HidDeviceDefinition<object?> definition)
    {
        FirmwareIdentity identity;
        using (FirmwareClient client = PicoPiConnection.OpenHid(device))
        {
            int protocolVersion = client.GetProtocolVersion();
            if (protocolVersion < FirmwareProtocol.PROTOCOL_VERSION)
            {
                ReportOutdated(device, protocolVersion);
                return [];
            }

            identity = client.Identify();
        }

        // The ids end at 2048 LEDs like for the WS281X controllers, the SETs and the turn off only cover those
        identity = identity with { Channels = [.. identity.Channels.Select((channel, index) => CapLeds(device, index + 1, channel))] };

        PicoPiConnection connection = new(device, identity, GetBoard(PicoPiConnection.GetBoardId(device, identity)), Options.UpdateMode, Logger, Name);

        // The ids number the channels from 1, like v1 did
        return [.. identity.Channels.Select((channel, index) => (channel, index))
                       .Where(x => x.channel.LedCount > 0)
                       .Select(x => new PicoPiDeviceDescriptor(Name, definition, connection, x.index + 1, x.channel.LedCount, x.channel.Pin))];
    }

    private FirmwareChannel CapLeds(HidDevice device, int channel, FirmwareChannel firmwareChannel)
    {
        if (firmwareChannel.LedCount <= LedMappings.MAX_LEDS_PER_CHANNEL) return firmwareChannel;

        bool isNew;
        lock (_boardsLock)
            isNew = _tooManyLeds.Add((device.DevicePath, channel));

        if (isNew)
            Logger.TooManyLeds(Name, device.DevicePath, channel, firmwareChannel.LedCount, LedMappings.MAX_LEDS_PER_CHANNEL);

        return firmwareChannel with { LedCount = LedMappings.MAX_LEDS_PER_CHANNEL };
    }

    private void ReportOutdated(HidDevice device, int protocolVersion)
    {
        lock (_boardsLock)
            if (!_outdated.Add(device.DevicePath)) return;

        Logger.OutdatedFirmware(Name, device.DevicePath, protocolVersion);
    }

    private PicoPiBoard GetBoard(string id)
    {
        lock (_boardsLock)
        {
            if (!_boards.TryGetValue(id, out PicoPiBoard? board))
            {
                // Every Pico gets its own loop, group 0 is not used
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
    /// The channels of the Pico are shown together with one SHOW per pass, its answer is the result of the pass.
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

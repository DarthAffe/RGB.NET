using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using HidSharp;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.PicoPi.Protocol;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the connection the channels of a Pico are written through.
/// </summary>
/// <remarks>
/// It is opened by the first channel using it and closed with the last one.
/// Every snapshot of the watcher creates a new connection, so devices created or rebound after a replug never use a stream from before it.
/// The channels post their colors, the pass is completed with one SHOW for all of them and waits for the answers.
/// </remarks>
internal sealed class PicoPiConnection
{
    #region Constants

    /// <summary>
    /// The time the Pico may take to answer.
    /// </summary>
    /// <remarks>
    /// A SHOW waits for the frame before, which takes up to 61 ms.
    /// </remarks>
    internal static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(1);

    #endregion

    #region Properties & Fields

    private readonly HidDevice _device;
    private readonly UpdateMode _updateMode;

    private readonly ILogger _logger;
    private readonly string _provider;

    private readonly Lock _lock = new();
    private FirmwareClient? _client;
    private int _users;
    private bool _isPosted;

    /// <summary>
    /// Gets the id of the board.
    /// </summary>
    internal string BoardId { get; }

    /// <summary>
    /// Gets the version of the firmware the Pico reported when it was described.
    /// </summary>
    internal int FirmwareVersion { get; }

    /// <summary>
    /// Gets the channels the Pico reported when it was described, numbered from 0 like in the firmware.
    /// </summary>
    internal ImmutableArray<FirmwareChannel> Channels { get; }

    /// <summary>
    /// Gets the board this connection belongs to.
    /// </summary>
    internal PicoPiBoard Board { get; }

    /// <summary>
    /// Gets a bool indicating whether the colors are sent through the bulk-interface.
    /// </summary>
    /// <remarks>
    /// It is set when the connection is opened.
    /// </remarks>
    internal bool UsesBulk { get; private set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiConnection"/> class.
    /// </summary>
    /// <remarks>
    /// Nothing is opened until <see cref="Acquire"/> is called.
    /// </remarks>
    /// <param name="device">The HID-interface of the Pico.</param>
    /// <param name="identity">The identity the Pico reported.</param>
    /// <param name="board">The board the connection belongs to.</param>
    /// <param name="updateMode">The interface the colors are sent through.</param>
    /// <param name="logger">The logger of the provider.</param>
    /// <param name="provider">The name of the provider.</param>
    internal PicoPiConnection(HidDevice device, FirmwareIdentity identity, PicoPiBoard board, UpdateMode updateMode, ILogger logger, string provider)
    {
        this._device = device;
        this.BoardId = GetBoardId(device, identity);
        this.FirmwareVersion = identity.FirmwareVersion;
        this.Channels = identity.Channels;
        this.Board = board;
        this._updateMode = updateMode;
        this._logger = logger;
        this._provider = provider;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the id of the board.
    /// </summary>
    /// <remarks>
    /// That is the unique id the firmware reported. Firmware without one is known by its device path.
    /// </remarks>
    /// <param name="device">The HID-interface of the Pico.</param>
    /// <param name="identity">The identity the Pico reported.</param>
    /// <returns>The id of the board.</returns>
    internal static string GetBoardId(HidDevice device, FirmwareIdentity identity) => identity.Id ?? device.DevicePath;

    /// <summary>
    /// Opens a conversation with the Pico through its HID-interface.
    /// </summary>
    /// <param name="device">The HID-interface of the Pico.</param>
    /// <returns>The opened client.</returns>
    internal static FirmwareClient OpenHid(HidDevice device)
    {
        HidStream stream = device.Open();
        try
        {
            stream.ReadTimeout = (int)TIMEOUT.TotalMilliseconds;
            stream.WriteTimeout = (int)TIMEOUT.TotalMilliseconds;
            return new FirmwareClient(new HidFirmwareTransport(stream, device.GetMaxOutputReportLength(), device.GetMaxInputReportLength()), TIMEOUT);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private FirmwareClient Open(bool isFirst)
    {
        if (_updateMode != UpdateMode.Hid)
        {
            try
            {
                FirmwareClient bulk = new(PicoPiBulkTransport.Open(_device, TIMEOUT), TIMEOUT);
                UsesBulk = true;
                return bulk;
            }
            catch (Exception ex) when (_updateMode == UpdateMode.Auto)
            {
                if (isFirst)
                    _logger.BulkUnavailable(ex, _provider, BoardId);
            }
            catch (Exception ex)
            {
                throw new RGBDeviceException("Failed to open the bulk-interface of the Pico. Make sure it runs firmware v2 and libusb is available.", ex);
            }
        }

        UsesBulk = false;
        return OpenHid(_device);
    }

    /// <summary>
    /// Adds a user to the connection and opens it if it is the first one.
    /// </summary>
    /// <exception cref="RGBDeviceException">The bulk-interface is required, but cannot be opened.</exception>
    internal void Acquire()
    {
        lock (_lock)
        {
            if (_users == 0)
            {
                _client = Open(true);
                Board.OnOpened(this);
            }

            _users++;
        }
    }

    /// <summary>
    /// Removes a user from the connection and closes it if it was the last one.
    /// </summary>
    /// <remarks>
    /// If no other connection to the Pico is open, its LEDs are turned off first.
    /// </remarks>
    internal void Release()
    {
        lock (_lock)
        {
            if ((_users == 0) || (--_users > 0)) return;

            try
            {
                if (Board.OnClosed(this) && (_client != null))
                    TurnOff(_client);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException) { }
            finally
            {
                Close();
                _isPosted = false;
            }
        }
    }

    private void TurnOff(FirmwareClient client)
    {
        for (int i = 0; i < Channels.Length; i++)
            if (Channels[i].LedCount > 0)
                client.Post(FirmwareProtocol.CreateSet(i, 0, Channels[i].LedCount));

        client.PostShow();
        client.WaitForAnswers();
    }

    /// <summary>
    /// Posts the colors of a channel.
    /// </summary>
    /// <remarks>
    /// They are shown and checked when the pass is completed, see <see cref="Complete"/>.
    /// </remarks>
    /// <param name="frame">The SET of the channel.</param>
    /// <returns><see cref="UpdateResult.Ok"/> if it was sent; otherwise <see cref="UpdateResult.Retry"/>.</returns>
    internal UpdateResult Send(ReadOnlySpan<byte> frame)
    {
        lock (_lock)
        {
            if (_users == 0) return UpdateResult.Retry;

            try
            {
                _client ??= Open(false);
                _client.Post(frame);
                _isPosted = true;
                return UpdateResult.Ok;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                Close();
                return UpdateResult.Retry;
            }
        }
    }

    /// <summary>
    /// Shows the colors posted in this pass and waits for the answers.
    /// </summary>
    /// <returns><see cref="UpdateResult.Ok"/> if the Pico took all of them; otherwise <see cref="UpdateResult.Retry"/>.</returns>
    internal UpdateResult Complete()
    {
        lock (_lock)
        {
            if (!_isPosted) return UpdateResult.Ok;

            _isPosted = false;

            // A channel failed and closed the connection, the colors posted before are lost
            if (_client == null) return UpdateResult.Retry;

            try
            {
                _client.PostShow();
                _client.WaitForAnswers();
                return UpdateResult.Ok;
            }
            // A frame that arrived broken is sent again
            catch (FirmwareException)
            {
                return UpdateResult.Retry;
            }
            // After a timeout the answers cannot be trusted anymore, the next pass starts over
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                Close();
                return UpdateResult.Retry;
            }
        }
    }

    // Called under the lock
    private void Close()
    {
        _client?.Dispose();
        _client = null;
    }

    #endregion
}

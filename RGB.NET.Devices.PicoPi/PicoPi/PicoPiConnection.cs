using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HidSharp;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the connection the channels of a Pico are written through. It's opened by the first channel using it and closed with the last one.
/// </summary>
/// <remarks>
/// Every snapshot of the watcher creates a new connection, so devices created or rebound after a replug never use a stream from before it.
/// </remarks>
internal sealed class PicoPiConnection
{
    #region Constants

    private const int AUTO_UPDATE_MODE_CHUNK_THRESHOLD = 2;
    private const int LEDS_PER_HID_CHUNK = PicoPiSDK.HID_OFFSET_MULTIPLIER / 3;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly HidDevice _device;
    private readonly UpdateMode _updateMode;
    private PicoPiSDK? _sdk;
    private int _users;

    /// <summary>
    /// Gets the firmware info the Pico reported when it was described.
    /// </summary>
    internal PicoPiFirmwareInfo Info { get; }

    /// <summary>
    /// Gets the board this connection belongs to.
    /// </summary>
    internal PicoPiBoard Board { get; }

    /// <summary>
    /// Gets a value indicating whether the updates are sent through the bulk-endpoint. It's set when the connection is opened.
    /// </summary>
    internal bool UsesBulk { get; private set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiConnection"/> class. Nothing is opened until <see cref="Acquire"/> is called.
    /// </summary>
    /// <param name="device">The HID-interface of the Pico.</param>
    /// <param name="info">The firmware info the Pico reported.</param>
    /// <param name="board">The board the connection belongs to.</param>
    /// <param name="updateMode">The way the updates are sent.</param>
    internal PicoPiConnection(HidDevice device, PicoPiFirmwareInfo info, PicoPiBoard board, UpdateMode updateMode)
    {
        this._device = device;
        this.Info = info;
        this.Board = board;
        this._updateMode = updateMode;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks if the bulk-endpoint is opened for the specified mode and channels.
    /// </summary>
    /// <param name="updateMode">The way the updates are sent.</param>
    /// <param name="channels">The channels of the Pico.</param>
    /// <returns><c>true</c> if bulk is used if it's supported; otherwise, <c>false</c>.</returns>
    internal static bool WantsBulk(UpdateMode updateMode, IReadOnlyList<(int channel, int ledCount, int pin)> channels)
        => updateMode switch
        {
            UpdateMode.HID => false,
            UpdateMode.BULK => true,
            // HID is faster as long as only a few reports are needed
            UpdateMode.Auto => channels.Sum(c => (c.ledCount + LEDS_PER_HID_CHUNK - 1) / LEDS_PER_HID_CHUNK) > AUTO_UPDATE_MODE_CHUNK_THRESHOLD,
            _ => throw new ArgumentOutOfRangeException(nameof(updateMode), updateMode, $"Update mode {updateMode} is not supported.")
        };

    /// <summary>
    /// Adds a user to the connection and opens it if it's the first one.
    /// </summary>
    /// <exception cref="RGBDeviceException">Bulk updates are required, but the Pico doesn't support them.</exception>
    internal void Acquire()
    {
        lock (_lock)
        {
            if (_sdk == null)
            {
                bool wantsBulk = WantsBulk(_updateMode, Info.Channels);
                PicoPiSDK sdk = new(_device, Info, wantsBulk);
                if ((_updateMode == UpdateMode.BULK) && !sdk.IsBulkSupported)
                {
                    sdk.Dispose();
                    throw new RGBDeviceException("Bulk updates aren't supported for this device. Make sure the firmware is built with bulk support and the libusb driver is installed.");
                }

                UsesBulk = wantsBulk && sdk.IsBulkSupported;
                _sdk = sdk;
                Board.OnOpened(this);
            }

            _users++;
        }
    }

    /// <summary>
    /// Removes a user from the connection and closes it if it was the last one.
    /// </summary>
    /// <remarks>
    /// If no other connection to the Pico is open, its leds are turned off first.
    /// </remarks>
    internal void Release()
    {
        lock (_lock)
        {
            if ((_sdk == null) || (--_users > 0)) return;

            PicoPiSDK sdk = _sdk;
            _sdk = null;

            try
            {
                if (Board.OnClosed(this))
                    sdk.Reset();
            }
            // the Pico might be gone already
            catch (Exception ex) when (ex is IOException or TimeoutException) { }
            finally
            {
                sdk.Dispose();
            }
        }
    }

    /// <summary>
    /// Sends the leds of the specified channel. With bulk they are sent with the next <see cref="Flush"/>.
    /// </summary>
    /// <param name="data">The colors of all leds of the channel, three bytes per led.</param>
    /// <param name="channel">The channel to update.</param>
    /// <returns>The result of the write.</returns>
    internal UpdateResult Send(ReadOnlySpan<byte> data, int channel)
    {
        lock (_lock)
        {
            if (_sdk == null) return UpdateResult.Retry;

            try
            {
                if (UsesBulk)
                    _sdk.SendBulkUpdate(data, channel);
                else
                    _sdk.SendHidUpdate(data, channel);

                return UpdateResult.Ok;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                return UpdateResult.Retry;
            }
        }
    }

    /// <summary>
    /// Sends the bulk-updates of all channels at once.
    /// </summary>
    /// <returns>The result of the write.</returns>
    internal UpdateResult Flush()
    {
        lock (_lock)
        {
            // a released connection has nothing left to send
            if (_sdk == null) return UpdateResult.Ok;

            try
            {
                _sdk.FlushBulk();
                return UpdateResult.Ok;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                return UpdateResult.Retry;
            }
        }
    }

    #endregion
}

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.WS281X.Protocol;

namespace RGB.NET.Devices.WS281X.Arduino;

/// <inheritdoc />
/// <summary>
/// Represents an Arduino running the 'RGB.NET_Arduino' sketch, talked to with protocol v2 over its serial port.
/// </summary>
/// <remarks>
/// A pass posts the colors of the channels that changed and a SHOW, then waits for all answers.
/// So nothing is sent while the Arduino shows, some cannot receive then.
/// </remarks>
internal sealed class ArduinoController : WS281XController
{
    #region Constants

    // Most Arduinos restart when the port is opened and miss what is sent while they boot, so the version is asked again.
    // Reads keep this timeout, the client repeats them until its own is over
    private static readonly TimeSpan HANDSHAKE_INTERVAL = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    private static readonly byte[] PING = FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_VERSION);

    /// <summary>
    /// The highest number of LEDs of a channel, limited by the stripe <see cref="LedId"/>s.
    /// </summary>
    internal const int MAX_LEDS = (LedId.LedStripe2048 - LedId.LedStripe1) + 1;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly string _port;
    private readonly int _baudRate;

    private FirmwareClient? _client;
    private ImmutableArray<FirmwareChannel> _firmwareChannels = [];
    private ImmutableArray<WS281XChannel> _channels = [];

    private bool _isPosted;
    private bool _isShowPending;

    #endregion

    #region Constructors

    internal ArduinoController(ArduinoWS281XDeviceDefinition definition, int index, WS281XControllerContext context)
        : base(definition, index, context)
    {
        this._port = definition.Port;
        this._baudRate = definition.BaudRate;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override async ValueTask<WS281XScan> ScanAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
            if (_client != null) return new WS281XScan(_channels, false);

        // The serial port only reads synchronously
        (FirmwareClient client, FirmwareIdentity identity) = await Task.Run(() => Connect(cancellationToken), CancellationToken.None).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            client.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }

        ImmutableArray<WS281XChannel> channels = GetChannels(identity);
        lock (_lock)
        {
            _client = client;
            _firmwareChannels = identity.Channels;
            _channels = channels;
        }

        return new WS281XScan(channels, true);
    }

    private (FirmwareClient Client, FirmwareIdentity Identity) Connect(CancellationToken cancellationToken)
    {
        ISerialConnection connection = Context.SerialConnector(_port, _baudRate, HANDSHAKE_INTERVAL);
        FirmwareClient client = new(new SerialFirmwareTransport(connection), HANDSHAKE_INTERVAL);
        try
        {
            connection.DiscardInBuffer();

            int version = GetProtocolVersion(client, cancellationToken);
            if (version < FirmwareProtocol.PROTOCOL_VERSION) throw new OutdatedFirmwareException(version);

            connection.WriteTimeout = Context.RequestTimeout;
            client.Timeout = Context.RequestTimeout;

            return (client, client.Identify());
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private int GetProtocolVersion(FirmwareClient client, CancellationToken cancellationToken)
    {
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                return client.GetProtocolVersion();
            }
            catch (TimeoutException) when (Stopwatch.GetElapsedTime(start) < Context.ConnectTimeout) { }
        }
    }

    // The channels are numbered from 1 in the ids, like the sketch always did
    private ImmutableArray<WS281XChannel> GetChannels(FirmwareIdentity identity)
    {
        ImmutableArray<WS281XChannel>.Builder channels = ImmutableArray.CreateBuilder<WS281XChannel>(identity.Channels.Length);
        for (int i = 0; i < identity.Channels.Length; i++)
        {
            int ledCount = identity.Channels[i].LedCount;
            if (ledCount == 0) continue;

            if (ledCount > MAX_LEDS)
            {
                Context.Logger.TooManyLeds(Context.Provider, Definition.Address, i + 1, ledCount, MAX_LEDS);
                ledCount = MAX_LEDS;
            }

            channels.Add(new WS281XChannel(i + 1, ledCount));
        }

        return channels.DrainToImmutable();
    }

    /// <inheritdoc />
    internal override UpdateQueue<int> CreateQueue(DeviceUpdateLoop loop, int channel, int ledCount) => new ArduinoUpdateQueue(loop, this, channel, ledCount);

    /// <inheritdoc />
    internal override void ConfigureLoop(DeviceUpdateLoop loop) => loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

    /// <summary>
    /// Posts the colors of a channel.
    /// </summary>
    /// <remarks>
    /// They are shown and checked when the pass is completed.
    /// </remarks>
    /// <param name="frame">The SET of all LEDs of the channel.</param>
    /// <returns><see cref="UpdateResult.Ok"/> if they were sent; otherwise <see cref="UpdateResult.DeviceGone"/>.</returns>
    internal UpdateResult SendColors(byte[] frame) => Post(frame, true);

    /// <summary>
    /// Posts a request that only checks that the controller still answers.
    /// </summary>
    /// <returns><see cref="UpdateResult.Ok"/> if it was sent; otherwise <see cref="UpdateResult.DeviceGone"/>.</returns>
    internal UpdateResult Ping() => Post(PING, false);

    private UpdateResult Post(byte[] frame, bool isColors)
    {
        lock (_lock)
        {
            if (_client == null) return UpdateResult.DeviceGone;

            try
            {
                _client.Post(frame);
                _isPosted = true;
                _isShowPending |= isColors;
                return UpdateResult.Ok;
            }
            catch (Exception ex)
            {
                Lose(ex);
                return UpdateResult.DeviceGone;
            }
        }
    }

    /// <inheritdoc />
    internal override UpdateResult OnUpdatePassCompleted()
    {
        lock (_lock)
        {
            if (!_isPosted) return UpdateResult.Ok;

            bool isShowPending = _isShowPending;
            _isPosted = false;
            _isShowPending = false;

            if (_client == null) return UpdateResult.DeviceGone;

            try
            {
                if (isShowPending)
                    _client.PostShow();

                _client.WaitForAnswers();
                return UpdateResult.Ok;
            }
            // A frame that arrived broken is sent again
            catch (FirmwareException)
            {
                return UpdateResult.Retry;
            }
            // After a timeout the answers cannot be trusted anymore, a new connection starts over
            catch (Exception ex)
            {
                Lose(ex);
                return UpdateResult.DeviceGone;
            }
        }
    }

    // Called under the lock
    private void Lose(Exception exception)
    {
        Context.Logger.ConnectionLost(exception, Context.Provider, Definition.Address);

        _client?.Dispose();
        _client = null;
        Context.ConnectionLost();
    }

    /// <inheritdoc />
    internal override async ValueTask DisconnectAsync()
    {
        FirmwareClient? client;
        ImmutableArray<FirmwareChannel> channels;
        lock (_lock)
        {
            client = _client;
            channels = _firmwareChannels;
            _client = null;
            _firmwareChannels = [];
            _channels = [];
            _isPosted = false;
            _isShowPending = false;
        }

        if (client != null)
            await Task.Run(() => TurnOff(client, channels)).ConfigureAwait(false);
    }

    private static void TurnOff(FirmwareClient client, ImmutableArray<FirmwareChannel> channels)
    {
        try
        {
            client.TurnOff(channels);
        }
        // The port is closed either way
        catch (Exception) { }
        finally
        {
            client.Dispose();
        }
    }

    #endregion
}

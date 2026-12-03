using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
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
/// So nothing is sent while the Arduino shows, some can't receive then.
/// </remarks>
internal sealed class ArduinoController : WS281XController
{
    #region Constants

    // most Arduinos restart when the port is opened and miss what's sent while they boot, so the version is asked again in this interval
    private static readonly TimeSpan HANDSHAKE_INTERVAL = TimeSpan.FromMilliseconds(250);

    // notices an unplugged controller while the colors don't change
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
    private ImmutableArray<WS281XChannel> _channels = [];

    // only used on the update loop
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

        // the serial port only reads synchronously, the handshake is bounded by the connect timeout
        (FirmwareClient client, ImmutableArray<WS281XChannel> channels) = await Task.Run(Connect, CancellationToken.None).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            client.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }

        lock (_lock)
        {
            _client = client;
            _channels = channels;
        }

        return new WS281XScan(channels, true);
    }

    private (FirmwareClient Client, ImmutableArray<WS281XChannel> Channels) Connect()
    {
        ISerialConnection connection = Context.SerialConnector(_port, _baudRate, HANDSHAKE_INTERVAL);
        FirmwareClient client = new(new SerialFirmwareTransport(connection), HANDSHAKE_INTERVAL);
        try
        {
            connection.DiscardInBuffer();

            int version = GetProtocolVersion(client);
            if (version < FirmwareProtocol.PROTOCOL_VERSION) throw new OutdatedFirmwareException(version);

            connection.ReadTimeout = Context.RequestTimeout;
            client.Timeout = Context.RequestTimeout;

            FirmwareIdentity identity = client.Identify();
            return (client, GetChannels(identity));
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    // a device that never answers, or keeps sending something else, gives up after the connect timeout
    private int GetProtocolVersion(FirmwareClient client)
    {
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return client.GetProtocolVersion();
            }
            catch (TimeoutException) when (Stopwatch.GetElapsedTime(start) < Context.ConnectTimeout) { }
        }
    }

    // the channels are numbered from 1 in the ids, like the sketch always did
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
    /// Posts the colors of a channel. They are shown and checked when the pass is completed.
    /// </summary>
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
                // the controller shows all channels at once, so it's done once per pass
                if (isShowPending)
                    _client.PostShow();

                _client.WaitForAnswers();
                return UpdateResult.Ok;
            }
            // a frame that arrived broken is sent again
            catch (FirmwareException)
            {
                return UpdateResult.Retry;
            }
            // after a timeout the answers can't be trusted anymore, a new connection starts over
            catch (Exception ex)
            {
                Lose(ex);
                return UpdateResult.DeviceGone;
            }
        }
    }

    // called under the lock
    private void Lose(Exception exception)
    {
        Context.Logger.ConnectionLost(exception, Context.Provider, Definition.Address);

        _client?.Dispose();
        _client = null;
        Context.ConnectionLost();
    }

    /// <inheritdoc />
    internal override ValueTask DisconnectAsync()
    {
        FirmwareClient? client;
        lock (_lock)
        {
            client = _client;
            _client = null;
            _channels = [];
            _isPosted = false;
            _isShowPending = false;
        }

        client?.Dispose();
        return ValueTask.CompletedTask;
    }

    #endregion
}

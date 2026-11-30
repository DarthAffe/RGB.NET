using System;
using System.Buffers.Text;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X.NodeMCU;

/// <summary>
/// Represents a NodeMCU running the 'RGB.NET_NodeMCU' sketch. It's configured through HTTP and sent the colors through UDP or HTTP.
/// </summary>
internal sealed class NodeMCUController : WS281XController
{
    #region Constants

    // the sketch receives at most 255 LEDs per channel
    internal const int MAX_LEDS = byte.MaxValue;
    internal const int HEADER_SIZE = 2;

    #endregion

    #region Properties & Fields

    private readonly NodeMCUWS281XDeviceDefinition _definition;
    private readonly Uri _baseAddress;
    private readonly Uri _configUri;
    private readonly Uri _resetUri;
    private readonly Uri _enableUdpUri;
    private readonly Uri _updateUri;

    // only used on the update loop
    private readonly byte[] _base64 = new byte[Base64.GetMaxEncodedToUtf8Length(HEADER_SIZE + (MAX_LEDS * 3))];

    private volatile HttpClient? _client;
    private volatile Socket? _socket;
    private volatile SocketAddress? _target;

    // only used by the scans
    private bool _isReachable;
    private bool _isReset;

    #endregion

    #region Constructors

    internal NodeMCUController(NodeMCUWS281XDeviceDefinition definition, int index, WS281XControllerContext context, Uri baseAddress)
        : base(definition, index, context)
    {
        this._definition = definition;
        this._baseAddress = baseAddress;

        _configUri = new Uri(baseAddress, "config");
        _resetUri = new Uri(baseAddress, "reset");
        _enableUdpUri = new Uri(baseAddress, "enableUDP");
        _updateUri = new Uri(baseAddress, "update");
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override async ValueTask<WS281XScan> ScanAsync(CancellationToken cancellationToken)
    {
        HttpClient client = _client ??= CreateClient();
        try
        {
            NodeMCUConfig config = await GetConfigAsync(client, cancellationToken).ConfigureAwait(false);
            ImmutableArray<WS281XChannel> channels = [.. config.Channels.Where(x => (x.Channel is > 0 and <= byte.MaxValue) && (x.Leds > 0))
                                                                        .DistinctBy(x => x.Channel)
                                                                        .Select(x => new WS281XChannel(x.Channel, Math.Min(x.Leds, MAX_LEDS)))];

            bool isNewConnection = !_isReachable;
            if (isNewConnection)
            {
                // the controller drops packets that aren't newer than the last one, the queues of this session start over
                if (!_isReset)
                {
                    await SendAsync(client, HttpMethod.Get, _resetUri, null, cancellationToken).ConfigureAwait(false);
                    _isReset = true;
                }

                // a restarted controller doesn't listen for UDP until it's told again
                if (_definition.UpdateMode == NodeMCUUpdateMode.Udp)
                    await EnableUdpAsync(client, cancellationToken).ConfigureAwait(false);

                _isReachable = true;
            }

            return new WS281XScan(channels, isNewConnection);
        }
        catch
        {
            _isReachable = false;
            throw;
        }
    }

    private HttpClient CreateClient()
    {
        HttpClient client = Context.HttpHandler == null ? new HttpClient() : new HttpClient(Context.HttpHandler, false);
        client.Timeout = Context.RequestTimeout;
        return client;
    }

    private async Task<NodeMCUConfig> GetConfigAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.GetAsync(_configUri, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync(NodeMCUJsonContext.Default.NodeMCUConfig, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("The NodeMCU returned no config.");
    }

    private async Task EnableUdpAsync(HttpClient client, CancellationToken cancellationToken)
    {
        StringContent content = new(_definition.Port.ToString(CultureInfo.InvariantCulture), Encoding.UTF8, "application/json");
        await SendAsync(client, HttpMethod.Post, _enableUdpUri, content, cancellationToken).ConfigureAwait(false);

        IPAddress address = await ResolveAsync(cancellationToken).ConfigureAwait(false);
        _socket ??= new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        _target = new IPEndPoint(address, _definition.Port).Serialize();
    }

    private async Task<IPAddress> ResolveAsync(CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(_baseAddress.DnsSafeHost, out IPAddress? address)) return address;

        // the ESP8266 is only reachable over IPv4
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(_baseAddress.DnsSafeHost, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
        return addresses.Length > 0 ? addresses[0] : throw new SocketException((int)SocketError.HostNotFound);
    }

    private static async Task SendAsync(HttpClient client, HttpMethod method, Uri uri, HttpContent? content, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(method, uri);
        request.Content = content;

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    /// <inheritdoc />
    internal override UpdateQueue<int> CreateQueue(DeviceUpdateLoop loop, int channel, int ledCount) => new NodeMCUUpdateQueue(loop, this, channel, ledCount);

    /// <summary>
    /// Sends the colors of a channel.
    /// </summary>
    /// <param name="packet">The sequence number, the channel and the colors of all its LEDs.</param>
    /// <returns><see cref="UpdateResult.Ok"/> if the colors were sent; otherwise <see cref="UpdateResult.Retry"/>.</returns>
    internal UpdateResult Send(byte[] packet)
    {
        if (_definition.UpdateMode == NodeMCUUpdateMode.Udp)
        {
            SocketAddress? target = _target;
            if (target == null) return UpdateResult.DeviceGone;

            try
            {
                _socket!.SendTo(packet, SocketFlags.None, target);
                return UpdateResult.Ok;
            }
            catch (SocketException)
            {
                return UpdateResult.Retry;
            }
        }

        HttpClient? client = _client;
        if (client == null) return UpdateResult.DeviceGone;

        Base64.EncodeToUtf8(packet, _base64, out _, out int length);

        using HttpRequestMessage request = new(HttpMethod.Post, _updateUri);
        request.Content = new ByteArrayContent(_base64, 0, length);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        try
        {
            using HttpResponseMessage response = client.Send(request);
            return response.IsSuccessStatusCode ? UpdateResult.Ok : UpdateResult.Retry;
        }
        catch (HttpRequestException)
        {
            return UpdateResult.Retry;
        }
        // the request timed out
        catch (OperationCanceledException)
        {
            return UpdateResult.Retry;
        }
    }

    /// <inheritdoc />
    internal override async ValueTask DisconnectAsync()
    {
        HttpClient? client = _client;
        _client = null;
        _target = null;

        // the LEDs are switched off, like when the controller boots
        if ((client != null) && _isReachable)
        {
            try
            {
                await SendAsync(client, HttpMethod.Get, _resetUri, null, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception) { }
        }

        client?.Dispose();
        _socket?.Dispose();
        _socket = null;
        _isReachable = false;
        _isReset = false;
    }

    #endregion
}

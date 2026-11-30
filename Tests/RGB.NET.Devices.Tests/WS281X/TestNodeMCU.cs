using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Tests.WS281X;

/// <summary>
/// A NodeMCU running the 'RGB.NET_NodeMCU' sketch, answering its web requests and receiving the UDP packets on a loopback port, instead of a real one.
/// </summary>
internal sealed class TestNodeMCU : HttpMessageHandler
{
    #region Constants

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));

    /// <summary>
    /// Gets the port the UDP packets are received on.
    /// </summary>
    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    /// <summary>
    /// Gets or sets the number of LEDs of every channel, as configured in the sketch.
    /// </summary>
    public int[] LedCounts { get; set; } = [3];

    /// <summary>
    /// Gets or sets a value indicating whether the controller answers.
    /// </summary>
    public bool IsReachable { get; set; } = true;

    /// <summary>
    /// Gets the number of resets.
    /// </summary>
    public int ResetCount => _resetCount;
    private int _resetCount;

    /// <summary>
    /// Gets the ports UDP was enabled on.
    /// </summary>
    public ConcurrentQueue<int> EnabledUdpPorts { get; } = new();

    /// <summary>
    /// Gets the decoded packets sent through HTTP and their content types.
    /// </summary>
    public ConcurrentQueue<(byte[] Packet, string ContentType)> HttpUpdates { get; } = new();

    #endregion

    #region Methods

    /// <summary>
    /// Gets the answer of the config endpoint, formatted like the sketch does.
    /// </summary>
    public string GetConfig()
        => $$"""{  "channels": [{{string.Join(",", LedCounts.Select((x, i) => $$"""    {      "channel": {{i + 1}},      "leds": {{x}}    }"""))}}  ]}""";

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsReachable) throw new HttpRequestException("The controller isn't reachable.");

        string body = string.Empty;
        if (request.Content != null)
            using (StreamReader reader = new(request.Content.ReadAsStream(cancellationToken), Encoding.UTF8))
                body = reader.ReadToEnd();

        switch (request.RequestUri!.AbsolutePath)
        {
            case "/config":
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(GetConfig(), Encoding.UTF8, "application/json") };

            case "/reset":
                Interlocked.Increment(ref _resetCount);
                return new HttpResponseMessage(HttpStatusCode.OK);

            case "/enableUDP" when request.Method == HttpMethod.Post:
                EnabledUdpPorts.Enqueue(int.Parse(body));
                return new HttpResponseMessage(HttpStatusCode.OK);

            case "/update" when request.Method == HttpMethod.Post:
                HttpUpdates.Enqueue((Convert.FromBase64String(body), request.Content!.Headers.ContentType?.MediaType));
                return new HttpResponseMessage(HttpStatusCode.OK);

            default:
                return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(Send(request, cancellationToken));

    /// <summary>
    /// Waits for the next UDP packet matching the specified condition, the others are dropped.
    /// </summary>
    /// <remarks>
    /// The firewall of Windows can drop all but the first of the packets sent right after each other to a new port, so tests wait for a frame they can tell apart.
    /// </remarks>
    public async Task<byte[]> ReceiveAsync(Func<byte[], bool> condition)
    {
        using CancellationTokenSource cts = new(RECEIVE_TIMEOUT);
        while (true)
        {
            byte[] packet = (await _udp.ReceiveAsync(cts.Token)).Buffer;
            if (condition(packet)) return packet;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _udp.Dispose();

        base.Dispose(disposing);
    }

    #endregion
}

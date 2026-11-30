using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Tests.WLED;

/// <summary>
/// A WLED device answering the info request and receiving the realtime packets on a loopback port, instead of a real device.
/// </summary>
internal sealed class TestWled : IDisposable
{
    #region Constants

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));

    /// <summary>
    /// Gets the port the realtime packets are received on.
    /// </summary>
    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    /// <summary>
    /// Gets or sets the name set in WLED.
    /// </summary>
    public string Name { get; set; } = "Desk";

    /// <summary>
    /// Gets or sets the reported MAC address.
    /// </summary>
    public string MacAddress { get; set; } = "a1b2c3d4e5f6";

    /// <summary>
    /// Gets or sets the number of LEDs.
    /// </summary>
    public int LedCount { get; set; } = 3;

    /// <summary>
    /// Gets or sets a value indicating whether the device answers.
    /// </summary>
    public bool IsReachable { get; set; } = true;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the answer of the info endpoint, with some of the fields the provider doesn't read.
    /// </summary>
    public string GetInfo()
        => $$$"""{"ver":"0.15.0","vid":2412100,"leds":{"count":{{{LedCount}}},"pwr":0,"fps":0,"maxseg":32,"seglc":[1]},"str":false,"name":"{{{Name}}}","udpport":{{{Port}}},"live":false,"brand":"WLED","product":"FOSS","mac":"{{{MacAddress}}}","ip":"127.0.0.1","wifi":{"rssi":-50}}""";

    /// <summary>
    /// Waits for the next realtime packet.
    /// </summary>
    public Task<byte[]> ReceiveAsync() => ReceiveAsync(_ => true);

    /// <summary>
    /// Waits for the next realtime packet matching the specified condition, the others are dropped.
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

    /// <summary>
    /// Gets a value indicating whether a packet was received that wasn't read yet.
    /// </summary>
    public bool HasPacket => _udp.Available > 0;

    /// <summary>
    /// Reads all received packets that weren't read yet, without waiting.
    /// </summary>
    public byte[][] ReceiveAvailable()
    {
        List<byte[]> packets = [];
        IPEndPoint sender = null;
        while (_udp.Available > 0)
            packets.Add(_udp.Receive(ref sender));

        return [.. packets];
    }

    public void Dispose() => _udp.Dispose();

    #endregion
}

/// <summary>
/// The network the provider sends its info requests to, the devices are found by the authority of the request.
/// </summary>
internal sealed class TestWledNetwork : HttpMessageHandler
{
    #region Properties & Fields

    /// <summary>
    /// Gets the devices by the host and port they answer on.
    /// </summary>
    public ConcurrentDictionary<string, TestWled> Devices { get; } = new();

    /// <summary>
    /// Gets the number of info requests.
    /// </summary>
    public int RequestCount => _requestCount;
    private int _requestCount;

    #endregion

    #region Methods

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);

        if (!Devices.TryGetValue(request.RequestUri!.Authority, out TestWled device) || !device.IsReachable) throw new HttpRequestException("The device isn't reachable.");
        if (request.RequestUri.AbsolutePath != "/json/info") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(device.GetInfo(), Encoding.UTF8, "application/json") });
    }

    #endregion
}

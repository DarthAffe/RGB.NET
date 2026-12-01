using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace RGB.NET.Devices.Tests.WLED;

/// <summary>
/// A WLED device on loopback ports, instead of a real one. Its web server answers the info request, the realtime packets are received on its UDP port.
/// </summary>
internal sealed class TestWled : IAsyncDisposable
{
    #region Constants

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private volatile UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));
    private LocalHttpServer _server;
    private readonly int _httpPort;

    /// <summary>
    /// Gets the address of the device, as it's configured in the definition.
    /// </summary>
    public string Address { get; }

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
    /// Gets the number of info requests.
    /// </summary>
    public int RequestCount => _requestCount;
    private int _requestCount;

    #endregion

    #region Constructors

    public TestWled()
    {
        _server = LocalHttpServer.Start(HandleAsync);
        _httpPort = _server.Port;
        Address = _server.Authority;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Switches the device off, its address doesn't answer anymore.
    /// </summary>
    public async Task UnplugAsync()
    {
        LocalHttpServer server = Interlocked.Exchange(ref _server, null);
        if (server != null)
            await server.DisposeAsync();
    }

    /// <summary>
    /// Switches the device on again, at the same address.
    /// </summary>
    public void Plug() => _server ??= LocalHttpServer.Start(HandleAsync, _httpPort);

    /// <summary>
    /// Changes the UDP port of the device, like a changed setting in WLED.
    /// </summary>
    public void MoveUdpPort() => Interlocked.Exchange(ref _udp, new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))).Dispose();

    private async Task HandleAsync(HttpContext context)
    {
        Interlocked.Increment(ref _requestCount);

        if (context.Request.Path != "/json/info")
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(GetInfo());
    }

    /// <summary>
    /// Gets the answer of the info endpoint, with some of the fields the provider doesn't read.
    /// </summary>
    private string GetInfo()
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

    public async ValueTask DisposeAsync()
    {
        await UnplugAsync();
        _udp.Dispose();
    }

    #endregion
}

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using RGB.NET.Devices.WLED;

namespace RGB.NET.Devices.Tests.WLED;

/// <summary>
/// A WLED device on loopback ports, instead of a real one. Its web server answers the info request, the DDP packets are received on port 4048.
/// </summary>
/// <remarks>
/// The DDP port is fixed and the machine might not route other loopback addresses, so the devices of a test share one receiver.
/// The test runs of the frameworks run side by side, a device waits until the other run released the port.
/// </remarks>
internal sealed class TestWled : IAsyncDisposable
{
    #region Constants

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan BIND_TIMEOUT = TimeSpan.FromSeconds(60);

    #endregion

    #region Properties & Fields

    private static readonly Lock _receiverLock = new();
    private static UdpClient _receiver;
    private static int _receiverUsers;

    private bool _isDisposed;

    private readonly UdpClient _udp;

    private LocalHttpServer _server;
    private readonly int _httpPort;

    /// <summary>
    /// Gets the address of the device, as it is configured in the definition.
    /// </summary>
    public string Address { get; }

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
    /// Gets or sets the width of the 2D matrix, 0 if the device is no matrix.
    /// </summary>
    public int MatrixWidth { get; set; }

    /// <summary>
    /// Gets or sets the height of the 2D matrix, 0 if the device is no matrix.
    /// </summary>
    public int MatrixHeight { get; set; }

    /// <summary>
    /// Gets or sets the version of the firmware.
    /// </summary>
    public string Version { get; set; } = "0.15.0";

    /// <summary>
    /// Gets or sets the number of characters of a field added to the info, for a host that answers with more than WLED.
    /// </summary>
    public int Padding { get; set; }

    private int _requestCount;
    /// <summary>
    /// Gets the number of info requests.
    /// </summary>
    public int RequestCount => _requestCount;

    #endregion

    #region Constructors

    public TestWled()
    {
        _udp = AcquireReceiver();
        _server = LocalHttpServer.Start(HandleAsync);
        _httpPort = _server.Port;
        Address = _server.Authority;
    }

    #endregion

    #region Methods

    private static UdpClient AcquireReceiver()
    {
        lock (_receiverLock)
        {
            if (_receiverUsers++ > 0) return _receiver;

            DateTime end = DateTime.UtcNow + BIND_TIMEOUT;
            while (true)
            {
                try
                {
                    return _receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, WledUpdateQueue.DDP_PORT));
                }
                catch (SocketException ex) when ((ex.SocketErrorCode == SocketError.AddressAlreadyInUse) && (DateTime.UtcNow < end))
                {
                    Thread.Sleep(20);
                }
                catch
                {
                    _receiverUsers--;
                    throw;
                }
            }
        }
    }

    private static void ReleaseReceiver()
    {
        lock (_receiverLock)
            if (--_receiverUsers == 0)
            {
                _receiver.Dispose();
                _receiver = null;
            }
    }

    /// <summary>
    /// Switches the device off, its address does not answer anymore.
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
    /// Gets the answer of the info endpoint, with some of the fields the provider does not read.
    /// </summary>
    private string GetInfo()
        => $$$"""{"ver":"{{{Version}}}","vid":2412100,"leds":{"count":{{{LedCount}}},{{{GetMatrix()}}}"pwr":0,"fps":0,"maxseg":32,"seglc":[1]},"str":false,"name":"{{{Name}}}","udpport":21324,"live":false,"brand":"WLED","product":"FOSS","mac":"{{{MacAddress}}}","ip":"127.0.0.1","wifi":{"rssi":-50},"pad":"{{{new string('x', Padding)}}}"}""";

    // WLED reports the matrix only if 2D is set up
    private string GetMatrix() => MatrixWidth > 0 ? $"\"matrix\":{{\"w\":{MatrixWidth},\"h\":{MatrixHeight}}}," : "";

    /// <summary>
    /// Waits for the next DDP packet, sent to any of the devices of the test.
    /// </summary>
    public Task<byte[]> ReceiveAsync() => ReceiveAsync(_ => true);

    /// <summary>
    /// Waits for the next DDP packet matching the specified condition, the others are dropped.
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
    /// Gets a value indicating whether a packet was received that was not read yet.
    /// </summary>
    public bool HasPacket => _udp.Available > 0;

    /// <summary>
    /// Reads all received packets that were not read yet, without waiting.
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

        if (!_isDisposed)
        {
            _isDisposed = true;
            ReleaseReceiver();
        }
    }

    #endregion
}

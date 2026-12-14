using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Tests.DMX;

/// <summary>
/// An E1.31-receiver on a loopback port, instead of a real one.
/// </summary>
internal sealed class TestE131Receiver : IDisposable
{
    #region Constants

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    internal const int CHANNELS_OFFSET = 126;

    #endregion

    #region Properties & Fields

    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));

    /// <summary>
    /// Gets the port the packets are received on.
    /// </summary>
    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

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

    #endregion

    #region Methods

    /// <summary>
    /// Waits for the next packet.
    /// </summary>
    public Task<byte[]> ReceiveAsync() => ReceiveAsync(_ => true);

    /// <summary>
    /// Waits for the next packet matching the specified condition, the others are dropped.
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
    /// Gets the value of the specified channel of a packet, channel 0 being the first DMX channel.
    /// </summary>
    public static byte Channel(byte[] packet, int channel) => packet[CHANNELS_OFFSET + channel];

    /// <summary>
    /// Gets the universe of a packet.
    /// </summary>
    public static int Universe(byte[] packet) => (packet[113] << 8) | packet[114];

    /// <summary>
    /// Gets a value indicating whether a packet tells that the universe is not sent anymore.
    /// </summary>
    public static bool IsTerminated(byte[] packet) => (packet[112] & 0x40) != 0;

    public void Dispose() => _udp.Dispose();

    #endregion
}

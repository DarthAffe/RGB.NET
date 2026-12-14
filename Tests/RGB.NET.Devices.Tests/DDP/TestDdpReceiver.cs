using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Tests.DDP;

/// <summary>
/// A DDP-receiver on a free local port, recording the packets it gets.
/// </summary>
internal sealed class TestDdpReceiver : IDisposable
{
    #region Constants

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    internal const int HEADER_SIZE = 10;

    #endregion

    #region Properties & Fields

    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));

    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    #endregion

    #region Methods

    public byte[][] ReceiveAvailable()
    {
        List<byte[]> packets = [];
        IPEndPoint sender = null;
        while (_udp.Available > 0)
            packets.Add(_udp.Receive(ref sender));

        return [.. packets];
    }

    public async Task<byte[]> ReceiveAsync(Func<byte[], bool> condition)
    {
        using CancellationTokenSource cts = new(RECEIVE_TIMEOUT);
        while (true)
        {
            byte[] packet = (await _udp.ReceiveAsync(cts.Token)).Buffer;
            if (condition(packet)) return packet;
        }
    }

    public static bool IsPush(byte[] packet) => (packet[0] & 0x01) != 0;

    public static int Sequence(byte[] packet) => packet[1] & 0x0F;

    // In LEDs, the packet counts bytes
    public static int Offset(byte[] packet) => (int)(BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(4)) / 3);

    public static int LedCount(byte[] packet) => BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(8)) / 3;

    public static (byte R, byte G, byte B) Color(byte[] packet, int index) => (packet[HEADER_SIZE + (index * 3)], packet[HEADER_SIZE + (index * 3) + 1], packet[HEADER_SIZE + (index * 3) + 2]);

    public static bool IsAll(byte[] packet, byte r, byte g, byte b)
    {
        for (int i = 0; i < LedCount(packet); i++)
            if (Color(packet, i) != (r, g, b))
                return false;

        return true;
    }

    public void Dispose() => _udp.Dispose();

    #endregion
}

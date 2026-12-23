using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using RGB.NET.Core;

// The frame is shared with RGB.NET.Devices.DDP, which compiles this file as well
#if RGBNET_DDP
namespace RGB.NET.Devices.DDP;
#else
namespace RGB.NET.Devices.WLED;
#endif

/// <summary>
/// Represents the RGB colors of a range of LEDs, sent as DDP packets.
/// </summary>
/// <remarks>
/// The frame is split into packets of up to 480 LEDs. The last one has the push flag, so the receiver shows the frame once it is complete.
/// See http://www.3waylabs.com/ddp/ for the protocol.
/// </remarks>
internal sealed class DdpFrame
{
    #region Constants

    /// <summary>
    /// The UDP port DDP is received on by default.
    /// </summary>
    internal const int DEFAULT_PORT = 4048;

    internal const int HEADER_SIZE = 10;
    internal const byte FLAGS_VERSION_1 = 0x40;
    internal const byte FLAG_PUSH = 0x01;
    internal const byte TYPE_RGB24 = 0x0B;
    internal const byte DESTINATION_DISPLAY = 1;

    // 1440 bytes of colors fit a UDP packet that is not fragmented, WLED sends the same
    internal const int MAX_LEDS_PER_PACKET = 480;

    #endregion

    #region Properties & Fields

    private readonly byte[][] _packets;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DdpFrame"/> class, all LEDs black.
    /// </summary>
    /// <param name="ledCount">The number of LEDs.</param>
    /// <param name="offset">The index of the first LED on the receiver.</param>
    internal DdpFrame(int ledCount, int offset = 0)
    {
        _packets = new byte[(ledCount + (MAX_LEDS_PER_PACKET - 1)) / MAX_LEDS_PER_PACKET][];
        for (int i = 0; i < _packets.Length; i++)
        {
            int start = i * MAX_LEDS_PER_PACKET;
            int length = Math.Min(MAX_LEDS_PER_PACKET, ledCount - start) * 3;

            byte[] packet = new byte[HEADER_SIZE + length];
            packet[0] = i == (_packets.Length - 1) ? (byte)(FLAGS_VERSION_1 | FLAG_PUSH) : FLAGS_VERSION_1;
            packet[2] = TYPE_RGB24;
            packet[3] = DESTINATION_DISPLAY;

            // The offset counts bytes, not LEDs
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4), (uint)((offset + start) * 3L));
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(8), (ushort)length);
            _packets[i] = packet;
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the color of the LED at the specified index.
    /// </summary>
    /// <param name="index">The index of the LED in the frame.</param>
    /// <param name="color">The color.</param>
    internal void SetColor(int index, Color color)
    {
        Span<byte> data = _packets[index / MAX_LEDS_PER_PACKET].AsSpan(HEADER_SIZE + ((index % MAX_LEDS_PER_PACKET) * 3), 3);
        data[0] = color.R8;
        data[1] = color.G8;
        data[2] = color.B8;
    }

    /// <summary>
    /// Sends all packets of the frame.
    /// </summary>
    /// <param name="socket">The UDP socket sending the packets.</param>
    /// <param name="address">The serialized endpoint of the receiver.</param>
    /// <param name="sequence">The sequence number of the last packet sent to the receiver, 0 before the first one.</param>
    /// <exception cref="SocketException">A packet could not be sent.</exception>
    internal void Send(Socket socket, SocketAddress address, ref byte sequence)
    {
        foreach (byte[] packet in _packets)
        {
            // The sequence runs from 1 to 15, 0 means it is not used
            sequence = (byte)((sequence % 15) + 1);
            packet[1] = sequence;

            socket.SendTo(packet, SocketFlags.None, address);
        }
    }

    #endregion
}

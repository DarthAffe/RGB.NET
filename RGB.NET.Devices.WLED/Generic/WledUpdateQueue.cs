using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue sending the LEDs of a WLED-device as DDP packets.
/// </summary>
/// <remarks>
/// A frame is split into packets of up to 480 LEDs. The last one has the push flag, so WLED shows the frame once it's complete.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the socket is released in OnDisposed.")]
internal sealed class WledUpdateQueue : UpdateQueue<int>
{
    #region Constants

    /// <summary>
    /// The UDP port WLED receives DDP on.
    /// </summary>
    internal const int DDP_PORT = 4048;

    internal const int HEADER_SIZE = 10;
    internal const byte FLAGS_VERSION_1 = 0x40;
    internal const byte FLAG_PUSH = 0x01;
    internal const byte TYPE_RGB24 = 0x0B;
    internal const byte DESTINATION_DISPLAY = 1;

    // 1440 bytes of colors fit a UDP packet that isn't fragmented, WLED sends the same
    internal const int MAX_LEDS_PER_PACKET = 480;

    #endregion

    #region Properties & Fields

    private readonly WledTarget _target;
    private readonly Socket _socket;
    private readonly byte[][] _packets;
    private byte _sequence;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WledUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="target">The endpoint of the device.</param>
    /// <param name="ledCount">The number of LEDs of the device.</param>
    internal WledUpdateQueue(DeviceUpdateLoop loop, WledTarget target, int ledCount)
        : base(loop)
    {
        this._target = target;

        _packets = new byte[(ledCount + (MAX_LEDS_PER_PACKET - 1)) / MAX_LEDS_PER_PACKET][];
        for (int i = 0; i < _packets.Length; i++)
        {
            int start = i * MAX_LEDS_PER_PACKET;
            int length = Math.Min(MAX_LEDS_PER_PACKET, ledCount - start) * 3;

            byte[] packet = new byte[HEADER_SIZE + length];
            packet[0] = i == (_packets.Length - 1) ? (byte)(FLAGS_VERSION_1 | FLAG_PUSH) : FLAGS_VERSION_1;
            packet[2] = TYPE_RGB24;
            packet[3] = DESTINATION_DISPLAY;
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4), (uint)(start * 3));
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(8), (ushort)length);
            _packets[i] = packet;
        }

        _socket = new Socket(target.EndPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = HEADER_SIZE + ((update.Key % MAX_LEDS_PER_PACKET) * 3);

            Span<byte> data = _packets[update.Key / MAX_LEDS_PER_PACKET].AsSpan(offset, 3);
            data[0] = update.Color.R8;
            data[1] = update.Color.G8;
            data[2] = update.Color.B8;
        }

        // UDP packets can get lost, so every write sends all LEDs
        SocketAddress address = _target.Address;
        foreach (byte[] packet in _packets)
        {
            // the sequence runs from 1 to 15, 0 would mean it isn't used
            _sequence = (byte)((_sequence % 15) + 1);
            packet[1] = _sequence;

            _socket.SendTo(packet, SocketFlags.None, address);
        }

        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _socket.Dispose();

    #endregion
}

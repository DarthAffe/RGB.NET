using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WLED;

/// <summary>
/// Represents the update-queue sending the LEDs of a WLED-device as UDP realtime packets.
/// </summary>
/// <remarks>
/// Up to 490 LEDs are sent in one DRGB packet. More are split into DNRGB packets of up to 489 LEDs.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the socket is released in OnDisposed.")]
internal sealed class WledUpdateQueue : UpdateQueue<int>
{
    #region Constants

    /// <summary>
    /// The seconds WLED waits after the last packet before it shows its own effects again.
    /// </summary>
    internal const byte REALTIME_TIMEOUT = 2;

    internal const byte PROTOCOL_DRGB = 2;
    internal const byte PROTOCOL_DNRGB = 4;

    // both fill the 1472 bytes of a UDP packet that isn't fragmented
    internal const int MAX_DRGB_LEDS = 490;
    internal const int MAX_DNRGB_LEDS = 489;

    #endregion

    #region Properties & Fields

    private readonly WledTarget _target;
    private readonly Socket _socket;
    private readonly byte[][] _packets;
    private readonly int _ledsPerPacket;
    private readonly int _headerSize;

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

        if (ledCount <= MAX_DRGB_LEDS)
        {
            _ledsPerPacket = MAX_DRGB_LEDS;
            _headerSize = 2;
            _packets = [new byte[_headerSize + (ledCount * 3)]];
            _packets[0][0] = PROTOCOL_DRGB;
            _packets[0][1] = REALTIME_TIMEOUT;
        }
        else
        {
            _ledsPerPacket = MAX_DNRGB_LEDS;
            _headerSize = 4;
            _packets = new byte[(ledCount + (MAX_DNRGB_LEDS - 1)) / MAX_DNRGB_LEDS][];
            for (int i = 0; i < _packets.Length; i++)
            {
                int start = i * MAX_DNRGB_LEDS;
                byte[] packet = new byte[_headerSize + (Math.Min(MAX_DNRGB_LEDS, ledCount - start) * 3)];
                packet[0] = PROTOCOL_DNRGB;
                packet[1] = REALTIME_TIMEOUT;
                packet[2] = (byte)(start >> 8);
                packet[3] = (byte)start;
                _packets[i] = packet;
            }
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
            int offset = _headerSize + ((update.Key % _ledsPerPacket) * 3);

            Span<byte> data = _packets[update.Key / _ledsPerPacket].AsSpan(offset, 3);
            data[0] = update.Color.R8;
            data[1] = update.Color.G8;
            data[2] = update.Color.B8;
        }

        // UDP packets can get lost, so every write sends all LEDs
        SocketAddress address = _target.Address;
        foreach (byte[] packet in _packets)
            _socket.SendTo(packet, SocketFlags.None, address);

        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _socket.Dispose();

    #endregion
}

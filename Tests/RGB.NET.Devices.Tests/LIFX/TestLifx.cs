using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Devices.LIFX;

namespace RGB.NET.Devices.Tests.LIFX;

/// <summary>
/// The kinds of LIFX devices <see cref="TestLifx"/> can play.
/// </summary>
internal enum TestLifxKind
{
    Bulb,
    LegacyStrip,
    ExtendedStrip,
    Matrix
}

/// <summary>
/// A tile of a <see cref="TestLifx"/> with <see cref="TestLifxKind.Matrix"/>.
/// </summary>
internal sealed record TestTile(int Width, int Height, float UserX = 0, float UserY = 0, short AccelX = 0, short AccelY = 0, short AccelZ = 0, int FrameBuffers = 2);

/// <summary>
/// A LIFX device on a free loopback port, instead of a real one. It answers the requests of the LAN protocol for its kind and records every other message.
/// </summary>
/// <remarks>
/// Unplugging it makes it stop answering, the port stays open so it can be plugged in again.
/// </remarks>
internal sealed class TestLifx : IDisposable
{
    #region Constants

    private const int HEADER_SIZE = 36;
    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;

    private readonly BlockingCollection<byte[]> _received = [];

    private volatile bool _isUnplugged;

    /// <summary>
    /// Gets the port the device listens on.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Gets the address of the device, as it is configured in the definition.
    /// </summary>
    public string Address => $"127.0.0.1:{Port}";

    /// <summary>
    /// Gets or sets the serial number, the first byte is sent first.
    /// </summary>
    public byte[] Serial { get; set; } = [0xD0, 0x73, 0xD5, 0x00, 0x13, 0x37];

    /// <summary>
    /// Gets or sets the label set in the LIFX app.
    /// </summary>
    public string Label { get; set; } = "Desk";

    /// <summary>
    /// Gets or sets the id of the product.
    /// </summary>
    public int ProductId { get; set; } = 32;

    /// <summary>
    /// Gets or sets the kind of the device.
    /// </summary>
    public TestLifxKind Kind { get; set; } = TestLifxKind.Bulb;

    /// <summary>
    /// Gets or sets the number of zones of a strip.
    /// </summary>
    public int ZoneCount { get; set; } = 3;

    /// <summary>
    /// Gets or sets the tiles of a matrix.
    /// </summary>
    public TestTile[] Tiles { get; set; } = [new TestTile(8, 8)];

    /// <summary>
    /// Gets or sets a value indicating whether requests the device does not support are answered with StateUnhandled.
    /// </summary>
    public bool AnswersUnhandled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only the label is answered, like a device that misses the requests after it.
    /// </summary>
    public bool AnswersOnlyTheLabel { get; set; }

    private int _requestCount;
    /// <summary>
    /// Gets the number of requests the device answered.
    /// </summary>
    public int RequestCount => _requestCount;

    #endregion

    #region Constructors

    public TestLifx()
    {
        _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        Port = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
        _loop = Task.Run(RunAsync);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Switches the device off, it does not answer anymore.
    /// </summary>
    public void Unplug() => _isUnplugged = true;

    /// <summary>
    /// Switches the device on again.
    /// </summary>
    public void Plug() => _isUnplugged = false;

    private async Task RunAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult result;
            try
            {
                result = await _udp.ReceiveAsync(_cts.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            if (_isUnplugged) continue;

            byte[] packet = result.Buffer;
            if (packet.Length < HEADER_SIZE) continue;

            byte[] answer = Answer(packet);
            if (answer != null)
            {
                Interlocked.Increment(ref _requestCount);
                await _udp.SendAsync(answer, result.RemoteEndPoint);
            }
            else if (!IsRequest(GetType(packet)))
                _received.Add(packet);
        }
    }

    private static bool IsRequest(ushort type) => type is 2 or 23 or 32 or 502 or 511 or 701;

    private byte[] Answer(byte[] request)
    {
        ushort type = GetType(request);
        if (AnswersOnlyTheLabel && (type != 23)) return null;

        return type switch
        {
            2 => CreateAnswer(request, 3, 5, payload =>
                                          {
                                              payload[0] = 1;
                                              BinaryPrimitives.WriteUInt32LittleEndian(payload[1..], (uint)Port);
                                          }),
            23 => CreateAnswer(request, 25, 32, payload => Encoding.UTF8.GetBytes(Label, payload)),
            32 => CreateAnswer(request, 33, 12, payload =>
                                           {
                                               BinaryPrimitives.WriteUInt32LittleEndian(payload, 1);
                                               BinaryPrimitives.WriteUInt32LittleEndian(payload[4..], (uint)ProductId);
                                           }),
            502 when Kind is TestLifxKind.LegacyStrip or TestLifxKind.ExtendedStrip => CreateAnswer(request, 503, 10, payload => payload[0] = (byte)ZoneCount),
            511 when Kind == TestLifxKind.ExtendedStrip => CreateAnswer(request, 512, 661, payload => BinaryPrimitives.WriteUInt16LittleEndian(payload, (ushort)ZoneCount)),
            701 when Kind == TestLifxKind.Matrix => CreateAnswer(request, 702, 882, WriteDeviceChain),
            _ when IsRequest(type) && AnswersUnhandled => CreateAnswer(request, 223, 2, payload => BinaryPrimitives.WriteUInt16LittleEndian(payload, type)),
            _ => null
        };
    }

    private void WriteDeviceChain(Span<byte> payload)
    {
        for (int i = 0; i < Tiles.Length; i++)
        {
            TestTile tile = Tiles[i];
            Span<byte> data = payload.Slice(1 + (i * 55), 55);
            BinaryPrimitives.WriteInt16LittleEndian(data, tile.AccelX);
            BinaryPrimitives.WriteInt16LittleEndian(data[2..], tile.AccelY);
            BinaryPrimitives.WriteInt16LittleEndian(data[4..], tile.AccelZ);
            BinaryPrimitives.WriteSingleLittleEndian(data[8..], tile.UserX);
            BinaryPrimitives.WriteSingleLittleEndian(data[12..], tile.UserY);
            data[16] = (byte)tile.Width;
            data[17] = (byte)tile.Height;
            data[18] = (byte)tile.FrameBuffers;
        }

        payload[881] = (byte)Tiles.Length;
    }

    private byte[] CreateAnswer(byte[] request, ushort type, int payloadSize, SpanAction write)
    {
        byte[] answer = new byte[HEADER_SIZE + payloadSize];
        BinaryPrimitives.WriteUInt16LittleEndian(answer, (ushort)answer.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(answer.AsSpan(2), 0x1400);
        request.AsSpan(4, 4).CopyTo(answer.AsSpan(4));
        Serial.CopyTo(answer.AsSpan(8));
        answer[23] = request[23];
        BinaryPrimitives.WriteUInt16LittleEndian(answer.AsSpan(32), type);

        write(answer.AsSpan(HEADER_SIZE));
        return answer;
    }

    /// <summary>
    /// Gets the type of a message.
    /// </summary>
    public static ushort GetType(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(32));

    /// <summary>
    /// Waits for the next message that is no request, matching the specified condition. The others are dropped.
    /// </summary>
    /// <remarks>
    /// The firewall of Windows can drop all but the first of the packets sent right after each other to a new port, so tests wait for a frame they can tell apart.
    /// </remarks>
    public byte[] Receive(Func<byte[], bool> condition)
    {
        using CancellationTokenSource cts = new(RECEIVE_TIMEOUT);
        while (true)
        {
            byte[] packet = _received.Take(cts.Token);
            if (condition(packet)) return packet;
        }
    }

    /// <summary>
    /// Waits for the next message of the specified type.
    /// </summary>
    public byte[] Receive(ushort type) => Receive(x => GetType(x) == type);

    /// <summary>
    /// Reads all received messages that were not read yet, without waiting.
    /// </summary>
    public byte[][] ReceiveAvailable()
    {
        List<byte[]> packets = [];
        while (_received.TryTake(out byte[] packet))
            packets.Add(packet);

        return [.. packets];
    }

    /// <summary>
    /// Reads the HSBK value at the specified offset of a message.
    /// </summary>
    public static (ushort Hue, ushort Saturation, ushort Brightness, ushort Kelvin) ReadColor(byte[] packet, int offset)
        => (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 2)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 4)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 6)));

    /// <summary>
    /// Reads the HSBK values of a message, starting at the specified offset.
    /// </summary>
    public static IEnumerable<(ushort Hue, ushort Saturation, ushort Brightness, ushort Kelvin)> ReadColors(byte[] packet, int offset, int count)
        => Enumerable.Range(0, count).Select(i => ReadColor(packet, offset + (i * 8)));

    public void Dispose()
    {
        _cts.Cancel();
        _udp.Dispose();
        _loop.Wait();
        _cts.Dispose();
        _received.Dispose();
    }

    #endregion

    private delegate void SpanAction(Span<byte> payload);
}

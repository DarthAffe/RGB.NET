using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

// The protocol is shared with RGB.NET.Devices.PicoPi, which compiles these files as well
#if RGBNET_PICOPI
namespace RGB.NET.Devices.PicoPi.Protocol;
#else
namespace RGB.NET.Devices.WS281X.Protocol;
#endif

/// <summary>
/// Represents protocol v2 the RGB.NET firmware is talked to with.
/// </summary>
/// <remarks>
/// The format is described in 'rgbnet_protocol.h' next to the Arduino sketch.
/// The constants are the ones of 'rgbnet_protocol.h', a test compares them.
/// </remarks>
internal static class FirmwareProtocol
{
    #region Constants

    internal const int PROTOCOL_VERSION = 2;

    internal const byte SYNC = 0xA5;
    internal const int HEADER_SIZE = 4;
    internal const int CRC_SIZE = 1;

    internal const byte TYPE_IDENTIFY = 0x01;
    internal const byte TYPE_SET = 0x02;
    internal const byte TYPE_SHOW = 0x03;
    internal const byte TYPE_CONFIGURE = 0x04;
    internal const byte TYPE_SAVE = 0x05;
    internal const byte TYPE_VERSION = 0x0F;

    internal const byte STATUS_OK = 0x00;
    internal const byte STATUS_BAD_CRC = 0x01;
    internal const byte STATUS_BAD_LENGTH = 0x02;
    internal const byte STATUS_UNKNOWN_TYPE = 0x03;
    internal const byte STATUS_BAD_CHANNEL = 0x04;
    internal const byte STATUS_OUT_OF_RANGE = 0x05;
    internal const byte STATUS_BAD_PIN = 0x06;
    internal const byte STATUS_UNSUPPORTED = 0x07;
    internal const byte STATUS_FAILED = 0x08;

    internal const string MAGIC = "RGB.NET";
    internal const int MAGIC_LENGTH = 7;

    internal const int MAX_CHANNELS = 8;
    internal const int MAX_ID_LENGTH = 8;

    internal const int SET_HEADER_SIZE = 5;

    internal const int HID_CHUNK_SIZE = 63;
    internal const int HID_MIN_REQUEST_CHUNK = 15;

    // The longest answer is IDENTIFY with all channels and the longest id
    internal const int MAX_RESPONSE_SIZE = HEADER_SIZE + 1 + MAGIC_LENGTH + 1 + 2 + 1 + MAX_ID_LENGTH + 2 + 1 + (3 * MAX_CHANNELS) + CRC_SIZE;

    /// <summary>
    /// The highest number of LEDs a single SET can carry.
    /// </summary>
    internal const int MAX_SET_LEDS = (ushort.MaxValue - SET_HEADER_SIZE) / 3;

    /// <summary>
    /// The prompt v1 firmware answers every command with.
    /// </summary>
    /// <remarks>
    /// It answers the version request with it as well.
    /// </remarks>
    internal const byte V1_PROMPT = (byte)'>';

    // CRC of every nibble, like the firmware computes it
    private static ReadOnlySpan<byte> CRC_TABLE => [0x00, 0x07, 0x0E, 0x09, 0x1C, 0x1B, 0x12, 0x15, 0x38, 0x3F, 0x36, 0x31, 0x24, 0x23, 0x2A, 0x2D];

    #endregion

    #region Methods

    /// <summary>
    /// Computes the CRC-8 (polynomial 0x07, initial value 0) of the specified data.
    /// </summary>
    internal static byte Crc8(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (byte value in data)
        {
            crc ^= value;
            crc = (byte)((crc << 4) ^ CRC_TABLE[crc >> 4]);
            crc = (byte)((crc << 4) ^ CRC_TABLE[crc >> 4]);
        }

        return crc;
    }

    /// <summary>
    /// Gets the size of a frame with the specified payload length.
    /// </summary>
    internal static int GetFrameSize(int payloadLength) => HEADER_SIZE + payloadLength + CRC_SIZE;

    /// <summary>
    /// Creates a request without payload.
    /// </summary>
    /// <param name="type">The type of the request.</param>
    /// <returns>The frame.</returns>
    internal static byte[] CreateRequest(byte type)
    {
        byte[] frame = new byte[GetFrameSize(0)];
        WriteHeader(frame, type, 0);
        Seal(frame);
        return frame;
    }

    /// <summary>
    /// Creates a SET request.
    /// </summary>
    /// <remarks>
    /// The colors are written to <see cref="GetColors"/>, then the frame is sealed with <see cref="Seal"/>.
    /// </remarks>
    /// <param name="channel">The channel, numbered from 0.</param>
    /// <param name="offset">The first LED.</param>
    /// <param name="count">The number of LEDs.</param>
    /// <returns>The frame with all colors black.</returns>
    internal static byte[] CreateSet(int channel, int offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(channel, byte.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MAX_SET_LEDS);

        int payloadLength = SET_HEADER_SIZE + (count * 3);
        byte[] frame = new byte[GetFrameSize(payloadLength)];
        WriteHeader(frame, TYPE_SET, payloadLength);

        Span<byte> header = frame.AsSpan(HEADER_SIZE, SET_HEADER_SIZE);
        header[0] = (byte)channel;
        BinaryPrimitives.WriteUInt16LittleEndian(header[1..], (ushort)offset);
        BinaryPrimitives.WriteUInt16LittleEndian(header[3..], (ushort)count);

        Seal(frame);
        return frame;
    }

    /// <summary>
    /// Gets the colors of a frame created by <see cref="CreateSet"/>.
    /// </summary>
    /// <remarks>
    /// There are three bytes per LED in the order red, green, blue.
    /// </remarks>
    internal static Span<byte> GetColors(byte[] setFrame) => setFrame.AsSpan(HEADER_SIZE + SET_HEADER_SIZE, setFrame.Length - HEADER_SIZE - SET_HEADER_SIZE - CRC_SIZE);

    /// <summary>
    /// Writes the changed colors into a frame created by <see cref="CreateSet"/> and seals it.
    /// </summary>
    /// <param name="setFrame">The frame, starting with the first LED of the channel.</param>
    /// <param name="changed">The changed LEDs, their key is the index on the channel.</param>
    internal static void WriteColors(byte[] setFrame, ReadOnlySpan<LedUpdate<int>> changed)
    {
        Span<byte> colors = GetColors(setFrame);
        foreach (LedUpdate<int> update in changed)
        {
            int offset = update.Key * 3;
            Color color = update.Color;
            colors[offset] = color.R8;
            colors[offset + 1] = color.G8;
            colors[offset + 2] = color.B8;
        }

        Seal(setFrame);
    }

    /// <summary>
    /// Writes the CRC of a frame whose payload was changed.
    /// </summary>
    internal static void Seal(Span<byte> frame) => frame[^1] = Crc8(frame[1..^1]);

    private static void WriteHeader(Span<byte> frame, byte type, int payloadLength)
    {
        frame[0] = SYNC;
        BinaryPrimitives.WriteUInt16LittleEndian(frame[1..], (ushort)payloadLength);
        frame[3] = type;
    }

    /// <summary>
    /// Reads the answer of an IDENTIFY request.
    /// </summary>
    /// <param name="data">The data of the answer, after its status.</param>
    /// <returns>The identity of the firmware.</returns>
    /// <exception cref="InvalidDataException">The data is not the identity of RGB.NET firmware.</exception>
    internal static FirmwareIdentity ParseIdentity(ReadOnlySpan<byte> data)
    {
        Reader reader = new(data);

        if (!reader.Read(MAGIC_LENGTH).SequenceEqual(Encoding.ASCII.GetBytes(MAGIC))) throw new InvalidDataException("The device is not running RGB.NET firmware.");

        int protocolVersion = reader.ReadByte();
        int firmwareVersion = reader.ReadUInt16();

        int idLength = reader.ReadByte();
        if (idLength > MAX_ID_LENGTH) throw new InvalidDataException($"The firmware reported an id of {idLength} bytes.");
        ReadOnlySpan<byte> id = reader.Read(idLength);

        int maxLeds = reader.ReadUInt16();

        int channelCount = reader.ReadByte();
        if (channelCount > MAX_CHANNELS) throw new InvalidDataException($"The firmware reported {channelCount} channels.");

        ImmutableArray<FirmwareChannel>.Builder channels = ImmutableArray.CreateBuilder<FirmwareChannel>(channelCount);
        for (int i = 0; i < channelCount; i++)
            channels.Add(new FirmwareChannel(reader.ReadUInt16(), reader.ReadByte()));

        if (!reader.IsAtEnd) throw new InvalidDataException("The identity of the firmware is longer than expected.");

        return new FirmwareIdentity(protocolVersion, firmwareVersion, idLength == 0 ? null : Convert.ToHexString(id), maxLeds, channels.MoveToImmutable());
    }

    #endregion

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;

        public readonly bool IsAtEnd => _position == _data.Length;

        public ReadOnlySpan<byte> Read(int count)
        {
            if ((_data.Length - _position) < count) throw new InvalidDataException("The answer of the firmware is shorter than expected.");

            ReadOnlySpan<byte> value = _data.Slice(_position, count);
            _position += count;
            return value;
        }

        public byte ReadByte() => Read(1)[0];

        public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Read(2));
    }
}

/// <summary>
/// Represents what RGB.NET firmware reports about itself.
/// </summary>
/// <param name="ProtocolVersion">The version of the protocol the firmware speaks.</param>
/// <param name="FirmwareVersion">The version of the firmware.</param>
/// <param name="Id">The unique id of the board as hex digits, <c>null</c> if it has none.</param>
/// <param name="MaxLeds">The highest number of LEDs a channel can be configured with.</param>
/// <param name="Channels">The channels, numbered from 0.</param>
internal sealed record FirmwareIdentity(int ProtocolVersion, int FirmwareVersion, string? Id, int MaxLeds, ImmutableArray<FirmwareChannel> Channels);

/// <summary>
/// Represents a channel of RGB.NET firmware.
/// </summary>
/// <param name="LedCount">The number of LEDs, 0 if the channel is not used.</param>
/// <param name="Pin">The pin the LEDs are connected to.</param>
internal readonly record struct FirmwareChannel(int LedCount, int Pin);

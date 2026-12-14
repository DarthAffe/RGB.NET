using System;
using System.Buffers.Binary;
using System.Text;

namespace RGB.NET.Devices.DMX.E131;

/// <summary>
/// Represents the layout of an E1.31 data packet as described in ANSI E1.31-2018.
/// </summary>
internal static class E131Packet
{
    #region Constants

    /// <summary>
    /// The number of DMX channels in a universe.
    /// </summary>
    internal const int CHANNEL_COUNT = 512;

    internal const int CID_OFFSET = 22;
    internal const int CID_LENGTH = 16;
    internal const int SOURCE_NAME_OFFSET = 44;
    internal const int SOURCE_NAME_LENGTH = 64;
    internal const int PRIORITY_OFFSET = 108;
    internal const int SEQUENCE_NUMBER_OFFSET = 111;
    internal const int OPTIONS_OFFSET = 112;
    internal const int UNIVERSE_OFFSET = 113;
    internal const int CHANNELS_OFFSET = 126;

    /// <summary>
    /// The length of a packet with all channels.
    /// </summary>
    internal const int LENGTH = CHANNELS_OFFSET + CHANNEL_COUNT;

    /// <summary>
    /// The longest source name in UTF-8 bytes, the last byte of the field is the terminating zero.
    /// </summary>
    internal const int MAX_SOURCE_NAME_BYTES = SOURCE_NAME_LENGTH - 1;

    internal const byte DEFAULT_PRIORITY = 100;

    /// <summary>
    /// The option telling the receivers that the source stops sending the universe.
    /// </summary>
    internal const byte OPTION_STREAM_TERMINATED = 0x40;

    private const int ROOT_LAYER_OFFSET = 16;
    private const int FRAMING_LAYER_OFFSET = 38;
    private const int DMP_LAYER_OFFSET = 115;

    private const ushort FLAGS = 0x7000;
    private const ushort PREAMBLE_SIZE = 0x0010;
    private const uint VECTOR_ROOT_E131_DATA = 0x00000004;
    private const uint VECTOR_E131_DATA_PACKET = 0x00000002;
    private const byte VECTOR_DMP_SET_PROPERTY = 0x02;
    private const byte ADDRESS_AND_DATA_TYPE = 0xA1;

    #endregion

    #region Methods

    /// <summary>
    /// Creates a packet with all channels at 0.
    /// </summary>
    /// <remarks>
    /// The sequence number is set when it is sent.
    /// </remarks>
    /// <param name="cid">The CID identifying the source.</param>
    /// <param name="sourceName">The name of the source, up to <see cref="MAX_SOURCE_NAME_BYTES"/> UTF-8 bytes.</param>
    /// <param name="universe">The universe.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Create(Guid cid, string sourceName, int universe)
    {
        byte[] packet = new byte[LENGTH];
        Span<byte> data = packet;

        // Root layer, the packet identifier is padded with zeros to 12 bytes
        BinaryPrimitives.WriteUInt16BigEndian(data, PREAMBLE_SIZE);
        "ASC-E1.17"u8.CopyTo(data[4..]);
        WriteLength(data, ROOT_LAYER_OFFSET);
        BinaryPrimitives.WriteUInt32BigEndian(data[(ROOT_LAYER_OFFSET + 2)..], VECTOR_ROOT_E131_DATA);
        cid.TryWriteBytes(data.Slice(CID_OFFSET, CID_LENGTH), bigEndian: true, out _);

        // Framing layer
        WriteLength(data, FRAMING_LAYER_OFFSET);
        BinaryPrimitives.WriteUInt32BigEndian(data[(FRAMING_LAYER_OFFSET + 2)..], VECTOR_E131_DATA_PACKET);
        Encoding.UTF8.GetBytes(sourceName, data.Slice(SOURCE_NAME_OFFSET, MAX_SOURCE_NAME_BYTES));
        data[PRIORITY_OFFSET] = DEFAULT_PRIORITY;
        BinaryPrimitives.WriteUInt16BigEndian(data[UNIVERSE_OFFSET..], (ushort)universe);

        // DMP layer, the first property is the start code 0 in front of the channels
        WriteLength(data, DMP_LAYER_OFFSET);
        data[DMP_LAYER_OFFSET + 2] = VECTOR_DMP_SET_PROPERTY;
        data[DMP_LAYER_OFFSET + 3] = ADDRESS_AND_DATA_TYPE;
        BinaryPrimitives.WriteUInt16BigEndian(data[(DMP_LAYER_OFFSET + 6)..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(data[(DMP_LAYER_OFFSET + 8)..], CHANNEL_COUNT + 1);

        return packet;
    }

    // Every layer starts with its length up to the end of the packet
    private static void WriteLength(Span<byte> data, int offset) => BinaryPrimitives.WriteUInt16BigEndian(data[offset..], (ushort)(FLAGS | (LENGTH - offset)));

    #endregion
}

using System;
using System.Buffers.Binary;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Contains the layout of the header of the LIFX LAN protocol.
/// </summary>
/// <remarks>
/// Every message starts with a header of 36 bytes, all fields are little endian. The payload of the message follows it.
/// </remarks>
internal static class LifxPacket
{
    #region Constants

    /// <summary>
    /// The size of the header of a message.
    /// </summary>
    internal const int HEADER_SIZE = 36;

    /// <summary>
    /// The port LIFX-devices receive messages on by default.
    /// </summary>
    internal const int DEFAULT_PORT = 56700;

    /// <summary>
    /// The flag asking the device for an answer with its state.
    /// </summary>
    internal const byte RES_REQUIRED = 0x01;

    /// <summary>
    /// The flag asking the device for an acknowledgement.
    /// </summary>
    internal const byte ACK_REQUIRED = 0x02;

    internal const int SEQUENCE_OFFSET = 23;

    private const int PROTOCOL_OFFSET = 2;
    private const int SOURCE_OFFSET = 4;
    private const int TARGET_OFFSET = 8;
    private const int FLAGS_OFFSET = 22;
    private const int TYPE_OFFSET = 32;

    // The protocol number takes the lowest 12 bits, followed by the addressable and tagged bits and two bits of origin
    private const ushort PROTOCOL = 1024;
    private const ushort PROTOCOL_MASK = 0x0FFF;
    private const ushort ADDRESSABLE = 0x1000;
    private const ushort TAGGED = 0x2000;

    #endregion

    #region Methods

    /// <summary>
    /// Creates a message with its payload set to zeros.
    /// </summary>
    /// <remarks>
    /// The sequence number is set when it is sent.
    /// </remarks>
    /// <param name="type">The type of the message.</param>
    /// <param name="payloadSize">The size of the payload.</param>
    /// <param name="source">The source identifying the provider, answers carry it.</param>
    /// <param name="target">The device the message is for. A message for all devices is sent tagged.</param>
    /// <param name="flags">The flags asking for answers, see <see cref="RES_REQUIRED"/> and <see cref="ACK_REQUIRED"/>.</param>
    /// <returns>The message.</returns>
    internal static byte[] Create(LifxMessageType type, int payloadSize, uint source, LifxSerial target, byte flags = 0)
    {
        byte[] packet = new byte[HEADER_SIZE + payloadSize];
        Span<byte> data = packet;

        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)packet.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(data[PROTOCOL_OFFSET..], (ushort)(PROTOCOL | ADDRESSABLE | (target.IsAll ? TAGGED : 0)));
        BinaryPrimitives.WriteUInt32LittleEndian(data[SOURCE_OFFSET..], source);
        target.Write(data[TARGET_OFFSET..]);
        data[FLAGS_OFFSET] = flags;
        BinaryPrimitives.WriteUInt16LittleEndian(data[TYPE_OFFSET..], (ushort)type);

        return packet;
    }

    /// <summary>
    /// Reads the header of a received message.
    /// </summary>
    /// <param name="data">The received bytes.</param>
    /// <param name="header">The header.</param>
    /// <returns><c>true</c> if the bytes start with a complete LIFX message; otherwise, <c>false</c>.</returns>
    internal static bool TryReadHeader(ReadOnlySpan<byte> data, out LifxHeader header)
    {
        header = default;
        if (data.Length < HEADER_SIZE) return false;

        int size = BinaryPrimitives.ReadUInt16LittleEndian(data);
        if ((size < HEADER_SIZE) || (size > data.Length)) return false;
        if ((BinaryPrimitives.ReadUInt16LittleEndian(data[PROTOCOL_OFFSET..]) & PROTOCOL_MASK) != PROTOCOL) return false;

        header = new LifxHeader(size,
                                BinaryPrimitives.ReadUInt32LittleEndian(data[SOURCE_OFFSET..]),
                                LifxSerial.Read(data[TARGET_OFFSET..]),
                                data[SEQUENCE_OFFSET],
                                (LifxMessageType)BinaryPrimitives.ReadUInt16LittleEndian(data[TYPE_OFFSET..]));
        return true;
    }

    #endregion
}

/// <summary>
/// Represents the header of a received message.
/// </summary>
/// <param name="Size">The size of the message including the header.</param>
/// <param name="Source">The source of the request the message answers.</param>
/// <param name="Target">The serial number of the device that sent the message.</param>
/// <param name="Sequence">The sequence number of the request the message answers.</param>
/// <param name="Type">The type of the message.</param>
internal readonly record struct LifxHeader(int Size, uint Source, LifxSerial Target, byte Sequence, LifxMessageType Type);

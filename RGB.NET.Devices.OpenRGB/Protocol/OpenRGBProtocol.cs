using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Contains the packet layout of the OpenRGB SDK protocol.
/// </summary>
/// <remarks>
/// Every packet starts with a header of 16 bytes: "ORGB", the device index, the packet id and the size of the data, all little endian.
/// </remarks>
internal static class OpenRGBProtocol
{
    #region Constants

    /// <summary>
    /// The size of the header of a packet.
    /// </summary>
    public const int HEADER_SIZE = 16;

    /// <summary>
    /// The highest protocol version the provider speaks.
    /// </summary>
    /// <remarks>
    /// Version 5 only adds data the provider does not use. Every server answers in the version requested.
    /// </remarks>
    public const uint MAX_PROTOCOL_VERSION = 4;

    /// <summary>
    /// The size of the data of an UpdateLeds packet in front of the colors.
    /// </summary>
    /// <remarks>
    /// That is the size field itself and the number of colors.
    /// </remarks>
    public const int UPDATE_LEDS_PREFIX_SIZE = sizeof(uint) + sizeof(ushort);

    public const int MAX_PACKET_SIZE = 64 * 1024 * 1024;

    #endregion

    #region Properties & Fields

    private static ReadOnlySpan<byte> Magic => "ORGB"u8;

    #endregion

    #region Methods

    /// <summary>
    /// Writes the header of a packet.
    /// </summary>
    /// <param name="destination">The span to write to, at least <see cref="HEADER_SIZE"/> bytes.</param>
    /// <param name="deviceIndex">The index of the controller the packet is for.</param>
    /// <param name="command">The id of the packet.</param>
    /// <param name="size">The size of the data following the header.</param>
    public static void WriteHeader(Span<byte> destination, uint deviceIndex, OpenRGBCommand command, int size)
    {
        Magic.CopyTo(destination);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[4..], deviceIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[8..], (uint)command);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[12..], (uint)size);
    }

    /// <summary>
    /// Sets the device index in the header of a packet.
    /// </summary>
    /// <param name="packet">The packet.</param>
    /// <param name="deviceIndex">The index of the controller the packet is for.</param>
    public static void SetDeviceIndex(Span<byte> packet, uint deviceIndex) => BinaryPrimitives.WriteUInt32LittleEndian(packet[4..], deviceIndex);

    /// <summary>
    /// Reads the header of a packet.
    /// </summary>
    /// <param name="header">The header, <see cref="HEADER_SIZE"/> bytes.</param>
    /// <param name="deviceIndex">The index of the controller the packet is for.</param>
    /// <param name="command">The id of the packet.</param>
    /// <param name="size">The size of the data following the header.</param>
    /// <exception cref="InvalidDataException">The header is not the one of an OpenRGB packet or announces too much data.</exception>
    public static void ReadHeader(ReadOnlySpan<byte> header, out uint deviceIndex, out OpenRGBCommand command, out int size)
    {
        if (!header[..4].SequenceEqual(Magic)) throw new InvalidDataException("The server sent a packet that is not an OpenRGB packet.");

        deviceIndex = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        command = (OpenRGBCommand)BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        if (dataSize > MAX_PACKET_SIZE) throw new InvalidDataException($"The server announced a packet of {dataSize} bytes.");

        size = (int)dataSize;
    }

    /// <summary>
    /// Reads the single unsigned integer the protocol version and controller count replies consist of.
    /// </summary>
    /// <param name="data">The data of the reply.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The reply is too short.</exception>
    public static uint ReadUInt32Reply(ReadOnlySpan<byte> data)
    {
        if (data.Length < sizeof(uint)) throw new InvalidDataException("The server sent a reply that is too short.");

        return BinaryPrimitives.ReadUInt32LittleEndian(data);
    }

    /// <summary>
    /// Creates the data of a request carrying a single unsigned integer.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The data.</returns>
    public static byte[] CreateUInt32Data(uint value)
    {
        byte[] data = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    /// <summary>
    /// Creates the data of a SetClientName packet: the name, null terminated.
    /// </summary>
    /// <param name="name">The name of the client.</param>
    /// <returns>The data.</returns>
    public static byte[] CreateClientNameData(string name)
    {
        byte[] data = new byte[Encoding.UTF8.GetByteCount(name) + 1];
        Encoding.UTF8.GetBytes(name, data);
        return data;
    }

    /// <summary>
    /// Creates the data of an UpdateMode packet.
    /// </summary>
    /// <remarks>
    /// It sets the mode as it was reported by the server.
    /// </remarks>
    /// <param name="modeIndex">The index of the mode.</param>
    /// <param name="modeData">The data of the mode as it was reported in the controller data.</param>
    /// <returns>The data.</returns>
    public static byte[] CreateUpdateModeData(int modeIndex, ReadOnlySpan<byte> modeData)
    {
        byte[] data = new byte[sizeof(uint) + sizeof(int) + modeData.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeof(uint)), modeIndex);
        modeData.CopyTo(data.AsSpan(sizeof(uint) + sizeof(int)));
        return data;
    }

    /// <summary>
    /// Creates a complete UpdateLeds packet with all LEDs black.
    /// </summary>
    /// <remarks>
    /// The device index is set before it is sent.
    /// </remarks>
    /// <param name="ledCount">The number of LEDs of the controller.</param>
    /// <returns>The packet.</returns>
    public static byte[] CreateUpdateLedsPacket(int ledCount)
    {
        int size = UPDATE_LEDS_PREFIX_SIZE + (ledCount * 4);
        byte[] packet = new byte[HEADER_SIZE + size];

        WriteHeader(packet, 0, OpenRGBCommand.UpdateLeds, size);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HEADER_SIZE), (uint)size);
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(HEADER_SIZE + sizeof(uint)), (ushort)ledCount);

        return packet;
    }

    /// <summary>
    /// Writes the color of a LED into an UpdateLeds packet.
    /// </summary>
    /// <param name="packet">The packet created by <see cref="CreateUpdateLedsPacket"/>.</param>
    /// <param name="led">The index of the LED in the controller.</param>
    /// <param name="color">The color.</param>
    public static void SetLedColor(Span<byte> packet, int led, Color color) => SetLedColor(packet, led, [color.R8, color.G8, color.B8, 0]);

    /// <summary>
    /// Writes the color of a LED into an UpdateLeds packet.
    /// </summary>
    /// <param name="packet">The packet created by <see cref="CreateUpdateLedsPacket"/>.</param>
    /// <param name="led">The index of the LED in the controller.</param>
    /// <param name="color">The 4 bytes of the color as the server reports it.</param>
    public static void SetLedColor(Span<byte> packet, int led, ReadOnlySpan<byte> color) => color.CopyTo(packet.Slice(HEADER_SIZE + UPDATE_LEDS_PREFIX_SIZE + (led * 4), 4));

    #endregion
}

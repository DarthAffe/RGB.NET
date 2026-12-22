using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Contains the payloads of the messages of the LIFX LAN protocol the provider uses.
/// </summary>
internal static class LifxMessages
{
    #region Constants

    /// <summary>
    /// The number of zones a SetExtendedColorZones message holds.
    /// </summary>
    internal const int EXTENDED_ZONES = 82;

    /// <summary>
    /// The number of zones a Set64 message holds.
    /// </summary>
    internal const int SET64_ZONES = 64;

    /// <summary>
    /// The value of a StateService naming the UDP service.
    /// </summary>
    internal const byte SERVICE_UDP = 1;

    internal const byte NO_APPLY = 0;
    internal const byte APPLY = 1;

    internal const int SET_COLOR_SIZE = 13;
    internal const int SET_COLOR_COLOR_OFFSET = 1;

    internal const int SET_LIGHT_POWER_SIZE = 6;

    internal const int SET_COLOR_ZONES_SIZE = 15;
    internal const int SET_COLOR_ZONES_END_OFFSET = 1;
    internal const int SET_COLOR_ZONES_COLOR_OFFSET = 2;
    internal const int SET_COLOR_ZONES_APPLY_OFFSET = 14;

    internal const int GET_COLOR_ZONES_SIZE = 2;

    internal const int SET_EXTENDED_COLOR_ZONES_SIZE = 664;
    internal const int SET_EXTENDED_COLOR_ZONES_APPLY_OFFSET = 4;
    internal const int SET_EXTENDED_COLOR_ZONES_INDEX_OFFSET = 5;
    internal const int SET_EXTENDED_COLOR_ZONES_COUNT_OFFSET = 7;
    internal const int SET_EXTENDED_COLOR_ZONES_COLORS_OFFSET = 8;

    internal const int SET64_SIZE = 522;
    internal const int SET64_COLORS_OFFSET = 10;

    internal const int COPY_FRAME_BUFFER_SIZE = 15;

    // Every field of the effects is 0 for the effect OFF
    internal const int SET_MULTI_ZONE_EFFECT_SIZE = 59;
    internal const int SET_TILE_EFFECT_SIZE = 188;

    internal const int STATE_SERVICE_SIZE = 5;
    internal const int STATE_LABEL_SIZE = 32;
    internal const int STATE_VERSION_SIZE = 12;
    internal const int STATE_ZONE_COUNT_SIZE = 1;
    internal const int STATE_EXTENDED_COLOR_ZONES_COUNT_SIZE = 2;

    internal const int STATE_DEVICE_CHAIN_SIZE = 882;
    internal const int TILE_SIZE = 55;
    internal const int MAX_TILES = 16;
    private const int STATE_DEVICE_CHAIN_TILES_OFFSET = 1;
    private const int STATE_DEVICE_CHAIN_COUNT_OFFSET = 881;

    private const ushort POWER_ON = ushort.MaxValue;

    #endregion

    #region Methods

    /// <summary>
    /// Creates a SetColor message setting the whole device to one color.
    /// </summary>
    /// <remarks>
    /// The color is at <see cref="SET_COLOR_COLOR_OFFSET"/> of the payload, it changes without transition.
    /// </remarks>
    internal static byte[] CreateSetColor(uint source, LifxSerial target)
        => LifxPacket.Create(LifxMessageType.SetColor, SET_COLOR_SIZE, source, target);

    /// <summary>
    /// Creates a SetLightPower message switching the device on without transition.
    /// </summary>
    internal static byte[] CreateSetLightPowerOn(uint source, LifxSerial target)
    {
        byte[] packet = LifxPacket.Create(LifxMessageType.SetLightPower, SET_LIGHT_POWER_SIZE, source, target);
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(LifxPacket.HEADER_SIZE), POWER_ON);
        return packet;
    }

    /// <summary>
    /// Creates a SetColorZones message buffering one zone of a strip.
    /// </summary>
    /// <remarks>
    /// The color is at <see cref="SET_COLOR_ZONES_COLOR_OFFSET"/> of the payload, it changes without transition.
    /// More zones are set with the last one at <see cref="SET_COLOR_ZONES_END_OFFSET"/>, all buffered ones are shown with <see cref="APPLY"/> at <see cref="SET_COLOR_ZONES_APPLY_OFFSET"/>.
    /// </remarks>
    /// <param name="source">The source identifying the provider.</param>
    /// <param name="target">The device.</param>
    /// <param name="zone">The zone, from 0 to 255.</param>
    internal static byte[] CreateSetColorZones(uint source, LifxSerial target, int zone)
    {
        byte[] packet = LifxPacket.Create(LifxMessageType.SetColorZones, SET_COLOR_ZONES_SIZE, source, target);
        Span<byte> payload = packet.AsSpan(LifxPacket.HEADER_SIZE);
        payload[0] = (byte)zone;
        payload[SET_COLOR_ZONES_END_OFFSET] = (byte)zone;
        return packet;
    }

    /// <summary>
    /// Creates a GetColorZones message asking for the specified zones.
    /// </summary>
    /// <param name="source">The source identifying the provider.</param>
    /// <param name="target">The device.</param>
    /// <param name="startIndex">The first zone.</param>
    /// <param name="endIndex">The last zone.</param>
    internal static byte[] CreateGetColorZones(uint source, LifxSerial target, byte startIndex, byte endIndex)
    {
        byte[] packet = LifxPacket.Create(LifxMessageType.GetColorZones, GET_COLOR_ZONES_SIZE, source, target);
        packet[LifxPacket.HEADER_SIZE] = startIndex;
        packet[LifxPacket.HEADER_SIZE + 1] = endIndex;
        return packet;
    }

    /// <summary>
    /// Creates a SetExtendedColorZones message setting up to <see cref="EXTENDED_ZONES"/> zones of a strip.
    /// </summary>
    /// <remarks>
    /// The colors start at <see cref="SET_EXTENDED_COLOR_ZONES_COLORS_OFFSET"/> of the payload, they change without transition.
    /// </remarks>
    /// <param name="source">The source identifying the provider.</param>
    /// <param name="target">The device.</param>
    /// <param name="zoneIndex">The first zone of the message.</param>
    /// <param name="count">The number of zones of the message.</param>
    /// <param name="apply"><see cref="APPLY"/> to show the zones and all buffered ones, <see cref="NO_APPLY"/> to buffer them.</param>
    internal static byte[] CreateSetExtendedColorZones(uint source, LifxSerial target, int zoneIndex, int count, byte apply)
    {
        byte[] packet = LifxPacket.Create(LifxMessageType.SetExtendedColorZones, SET_EXTENDED_COLOR_ZONES_SIZE, source, target);
        Span<byte> payload = packet.AsSpan(LifxPacket.HEADER_SIZE);
        payload[SET_EXTENDED_COLOR_ZONES_APPLY_OFFSET] = apply;
        BinaryPrimitives.WriteUInt16LittleEndian(payload[SET_EXTENDED_COLOR_ZONES_INDEX_OFFSET..], (ushort)zoneIndex);
        payload[SET_EXTENDED_COLOR_ZONES_COUNT_OFFSET] = (byte)count;
        return packet;
    }

    /// <summary>
    /// Creates a Set64 message setting a rectangle of up to <see cref="SET64_ZONES"/> zones of a tile, row by row.
    /// </summary>
    /// <remarks>
    /// The colors start at <see cref="SET64_COLORS_OFFSET"/> of the payload, they change without transition.
    /// </remarks>
    /// <param name="source">The source identifying the provider.</param>
    /// <param name="target">The device.</param>
    /// <param name="tileIndex">The tile in the chain.</param>
    /// <param name="frameBuffer">The frame buffer to write, 0 is the visible one.</param>
    /// <param name="y">The first row of the rectangle.</param>
    /// <param name="width">The width of the rectangle, the rectangle starts at the first column.</param>
    internal static byte[] CreateSet64(uint source, LifxSerial target, int tileIndex, int frameBuffer, int y, int width)
    {
        byte[] packet = LifxPacket.Create(LifxMessageType.Set64, SET64_SIZE, source, target);
        Span<byte> payload = packet.AsSpan(LifxPacket.HEADER_SIZE);
        payload[0] = (byte)tileIndex;
        payload[1] = 1;
        payload[2] = (byte)frameBuffer;
        payload[4] = (byte)y;
        payload[5] = (byte)width;
        return packet;
    }

    /// <summary>
    /// Creates a CopyFrameBuffer message showing the whole frame buffer 1 of a tile without transition.
    /// </summary>
    /// <param name="source">The source identifying the provider.</param>
    /// <param name="target">The device.</param>
    /// <param name="tileIndex">The tile in the chain.</param>
    /// <param name="width">The width of the tile.</param>
    /// <param name="height">The height of the tile.</param>
    internal static byte[] CreateCopyFrameBuffer(uint source, LifxSerial target, int tileIndex, int width, int height)
    {
        byte[] packet = LifxPacket.Create(LifxMessageType.CopyFrameBuffer, COPY_FRAME_BUFFER_SIZE, source, target);
        Span<byte> payload = packet.AsSpan(LifxPacket.HEADER_SIZE);
        payload[0] = (byte)tileIndex;
        payload[1] = 1;
        payload[2] = 1;
        payload[8] = (byte)width;
        payload[9] = (byte)height;
        return packet;
    }

    /// <summary>
    /// Creates a message stopping the firmware effect of a strip.
    /// </summary>
    internal static byte[] CreateStopMultiZoneEffect(uint source, LifxSerial target)
        => LifxPacket.Create(LifxMessageType.SetMultiZoneEffect, SET_MULTI_ZONE_EFFECT_SIZE, source, target);

    /// <summary>
    /// Creates a message stopping the firmware effect of a matrix.
    /// </summary>
    internal static byte[] CreateStopTileEffect(uint source, LifxSerial target)
        => LifxPacket.Create(LifxMessageType.SetTileEffect, SET_TILE_EFFECT_SIZE, source, target);

    /// <summary>
    /// Reads a StateService message.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <param name="service">The service, see <see cref="SERVICE_UDP"/>.</param>
    /// <param name="port">The port of the service.</param>
    /// <returns><c>true</c> if the payload is complete; otherwise, <c>false</c>.</returns>
    internal static bool TryReadStateService(ReadOnlySpan<byte> payload, out byte service, out int port)
    {
        service = 0;
        port = 0;
        if (payload.Length < STATE_SERVICE_SIZE) return false;

        uint value = BinaryPrimitives.ReadUInt32LittleEndian(payload[1..]);
        if ((value == 0) || (value > ushort.MaxValue)) return false;

        service = payload[0];
        port = (int)value;
        return true;
    }

    /// <summary>
    /// Reads the label of a StateLabel message.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The label, empty if none is set.</returns>
    internal static string ReadLabel(ReadOnlySpan<byte> payload)
    {
        payload = payload[..Math.Min(payload.Length, STATE_LABEL_SIZE)];

        int end = payload.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? payload : payload[..end]).Trim();
    }

    /// <summary>
    /// Reads the product of a StateVersion message.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <param name="productId">The id of the product.</param>
    /// <returns><c>true</c> if the payload is complete; otherwise, <c>false</c>.</returns>
    internal static bool TryReadProductId(ReadOnlySpan<byte> payload, out int productId)
    {
        productId = 0;
        if (payload.Length < STATE_VERSION_SIZE) return false;

        productId = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]), int.MaxValue);
        return true;
    }

    /// <summary>
    /// Reads the number of zones of a StateZone, StateMultiZone or StateExtendedColorZones message.
    /// </summary>
    /// <param name="type">The type of the message.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="zoneCount">The number of zones of the strip.</param>
    /// <returns><c>true</c> if the message tells the number of zones; otherwise, <c>false</c>.</returns>
    internal static bool TryReadZoneCount(LifxMessageType type, ReadOnlySpan<byte> payload, out int zoneCount)
    {
        zoneCount = type switch
        {
            LifxMessageType.StateZone or LifxMessageType.StateMultiZone when payload.Length >= STATE_ZONE_COUNT_SIZE => payload[0],
            LifxMessageType.StateExtendedColorZones when payload.Length >= STATE_EXTENDED_COLOR_ZONES_COUNT_SIZE => BinaryPrimitives.ReadUInt16LittleEndian(payload),
            _ => 0
        };

        return zoneCount > 0;
    }

    /// <summary>
    /// Reads the tiles of a StateDeviceChain message.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <param name="tiles">The tiles in the order of the chain.</param>
    /// <returns><c>true</c> if the message describes at least one tile with zones and none wider than a Set64 message; otherwise, <c>false</c>.</returns>
    internal static bool TryReadDeviceChain(ReadOnlySpan<byte> payload, out ImmutableArray<LifxTile> tiles)
    {
        tiles = [];
        if (payload.Length < STATE_DEVICE_CHAIN_SIZE) return false;

        // A chain longer than the 16 tiles of a message is not known to exist, its first message starts at tile 0
        if (payload[0] != 0) return false;

        int count = Math.Min((int)payload[STATE_DEVICE_CHAIN_COUNT_OFFSET], MAX_TILES);
        ImmutableArray<LifxTile>.Builder builder = ImmutableArray.CreateBuilder<LifxTile>(count);
        for (int i = 0; i < count; i++)
        {
            LifxTile tile = LifxTile.Read(payload.Slice(STATE_DEVICE_CHAIN_TILES_OFFSET + (i * TILE_SIZE), TILE_SIZE));
            // A row has to fit into one Set64
            if ((tile.Width == 0) || (tile.Height == 0) || (tile.Width > SET64_ZONES)) return false;

            builder.Add(tile);
        }

        tiles = builder.MoveToImmutable();
        return tiles.Length > 0;
    }

    #endregion
}

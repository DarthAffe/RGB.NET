using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.LIFX;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue sending the zones of a LIFX-device.
/// </summary>
/// <remarks>
/// The messages are built once and the colors are written into them. Every write sends all zones, without asking for answers.
/// Strips with extended zones get one message per 82 zones, older strips one per run of zones with the same color. Both buffer the zones and show them with the last message.
/// Tiles get one Set64 each. Larger tiles are written into their second frame buffer and copied to the visible one, so the frame shows at once.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the socket is released in OnDisposed.")]
internal sealed class LifxUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly LifxTarget _target;
    private readonly Socket _socket;

    private readonly byte[][] _packets;
    private readonly byte[][] _preparation;
    private readonly bool _isLinear;

    // The message and the offset in it the color of every zone is written to
    private readonly int[] _zonePackets;
    private readonly int[] _zoneOffsets;

    private byte _sequence;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LifxUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="target">The endpoint of the device.</param>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="source">The source identifying the provider.</param>
    internal LifxUpdateQueue(DeviceUpdateLoop loop, LifxTarget target, LifxDeviceDescriptor descriptor, uint source)
        : base(loop, MAX_COLOR_RESOLUTION)
    {
        this._target = target;

        LifxZones zones = descriptor.Zones;
        LifxSerial serial = descriptor.Serial;

        _isLinear = zones.Layout == LifxZoneLayout.Linear;
        _zonePackets = new int[zones.ZoneCount];
        _zoneOffsets = new int[zones.ZoneCount];

        List<byte[]> packets = [];
        switch (zones.Layout)
        {
            case LifxZoneLayout.Linear:
                for (int zone = 0; zone < zones.ZoneCount; zone++)
                {
                    Map(zone, packets.Count, LifxMessages.SET_COLOR_ZONES_COLOR_OFFSET);
                    packets.Add(LifxMessages.CreateSetColorZones(source, serial, zone));
                }

                _preparation = [LifxMessages.CreateSetLightPowerOn(source, serial), LifxMessages.CreateStopMultiZoneEffect(source, serial)];
                break;

            case LifxZoneLayout.ExtendedLinear:
                for (int start = 0; start < zones.ZoneCount; start += LifxMessages.EXTENDED_ZONES)
                {
                    int count = Math.Min(LifxMessages.EXTENDED_ZONES, zones.ZoneCount - start);
                    byte apply = (start + count) >= zones.ZoneCount ? LifxMessages.APPLY : LifxMessages.NO_APPLY;
                    for (int i = 0; i < count; i++)
                        Map(start + i, packets.Count, LifxMessages.SET_EXTENDED_COLOR_ZONES_COLORS_OFFSET + (i * LifxColor.SIZE));

                    packets.Add(LifxMessages.CreateSetExtendedColorZones(source, serial, start, count, apply));
                }

                _preparation = [LifxMessages.CreateSetLightPowerOn(source, serial), LifxMessages.CreateStopMultiZoneEffect(source, serial)];
                break;

            case LifxZoneLayout.Matrix:
                AddTiles(packets, zones, source, serial);
                _preparation = [LifxMessages.CreateSetLightPowerOn(source, serial), LifxMessages.CreateStopTileEffect(source, serial)];
                break;

            default:
                Map(0, 0, LifxMessages.SET_COLOR_COLOR_OFFSET);
                packets.Add(LifxMessages.CreateSetColor(source, serial));
                _preparation = [LifxMessages.CreateSetLightPowerOn(source, serial)];
                break;
        }

        _packets = [.. packets];

        // Zones that were never written are black with the white point set
        for (int zone = 0; zone < _zonePackets.Length; zone++)
            LifxColor.Write(GetColor(zone), Color.FromRgb(0, 0, 0));

        target.RequestPreparation();
        _socket = new Socket(target.EndPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
    }

    #endregion

    #region Methods

    private void AddTiles(List<byte[]> packets, LifxZones zones, uint source, LifxSerial serial)
    {
        int zone = 0;
        for (int tileIndex = 0; tileIndex < zones.Tiles.Length; tileIndex++)
        {
            LifxTile tile = zones.Tiles[tileIndex];

            // A tile with more zones than a Set64 holds is written in bands of rows
            bool isBanded = tile.ZoneCount > LifxMessages.SET64_ZONES;
            bool isCopied = isBanded && (tile.FrameBuffers > 1);
            int rowsPerBand = isBanded ? Math.Max(1, LifxMessages.SET64_ZONES / tile.Width) : tile.Height;

            for (int y = 0; y < tile.Height; y += rowsPerBand)
            {
                int rows = Math.Min(rowsPerBand, tile.Height - y);
                for (int i = 0; i < (rows * tile.Width); i++)
                    Map(zone + (y * tile.Width) + i, packets.Count, LifxMessages.SET64_COLORS_OFFSET + (i * LifxColor.SIZE));

                packets.Add(LifxMessages.CreateSet64(source, serial, tileIndex, isCopied ? 1 : 0, y, tile.Width));
            }

            if (isCopied)
                packets.Add(LifxMessages.CreateCopyFrameBuffer(source, serial, tileIndex, tile.Width, tile.Height));

            zone += tile.ZoneCount;
        }
    }

    private void Map(int zone, int packet, int payloadOffset)
    {
        _zonePackets[zone] = packet;
        _zoneOffsets[zone] = LifxPacket.HEADER_SIZE + payloadOffset;
    }

    private Span<byte> GetColor(int zone) => _packets[_zonePackets[zone]].AsSpan(_zoneOffsets[zone], LifxColor.SIZE);

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
            LifxColor.Write(GetColor(update.Key), update.Color);

        SocketAddress address = _target.Address;
        if (_target.TakePreparation())
            foreach (byte[] packet in _preparation)
                Send(packet, address);

        // UDP packets can get lost, so every write sends all zones
        if (_isLinear)
            SendRuns(address);
        else
            foreach (byte[] packet in _packets)
                Send(packet, address);

        return UpdateResult.Ok;
    }

    // Neighboring zones with the same color share the message of the first one
    private void SendRuns(SocketAddress address)
    {
        int start = 0;
        while (start < _packets.Length)
        {
            int end = start;
            while (((end + 1) < _packets.Length) && GetColor(end + 1).SequenceEqual(GetColor(start)))
                end++;

            byte[] packet = _packets[start];
            packet[LifxPacket.HEADER_SIZE + LifxMessages.SET_COLOR_ZONES_END_OFFSET] = (byte)end;
            packet[LifxPacket.HEADER_SIZE + LifxMessages.SET_COLOR_ZONES_APPLY_OFFSET] = end == (_packets.Length - 1) ? LifxMessages.APPLY : LifxMessages.NO_APPLY;
            Send(packet, address);

            start = end + 1;
        }
    }

    private void Send(byte[] packet, SocketAddress address)
    {
        packet[LifxPacket.SEQUENCE_OFFSET] = _sequence++;
        _socket.SendTo(packet, SocketFlags.None, address);
    }

    /// <inheritdoc />
    protected override void OnRebind() => _target.RequestPreparation();

    /// <inheritdoc />
    protected override void OnDisposed() => _socket.Dispose();

    #endregion
}

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents a tile in the chain of a LIFX-device with a matrix of zones.
/// </summary>
/// <remarks>
/// The zones of a tile are numbered row by row, starting at the top left of a tile that is right side up.
/// </remarks>
/// <param name="Width">The number of zones in a row.</param>
/// <param name="Height">The number of zones in a column.</param>
/// <param name="UserX">The horizontal position of the center of the tile set in the LIFX app, in tile widths.</param>
/// <param name="UserY">The vertical position of the center of the tile set in the LIFX app, in tile widths, upwards.</param>
/// <param name="Orientation">The orientation of the tile.</param>
/// <param name="FrameBuffers">The number of frame buffers of the tile.</param>
internal readonly record struct LifxTile(int Width, int Height, float UserX, float UserY, LifxTileOrientation Orientation, int FrameBuffers)
{
    #region Constants

    /// <summary>
    /// The size of a zone on the surface.
    /// </summary>
    internal const float ZONE_SIZE = 10;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the number of zones of the tile.
    /// </summary>
    internal int ZoneCount => Width * Height;

    #endregion

    #region Methods

    /// <summary>
    /// Reads a tile from a StateDeviceChain message.
    /// </summary>
    /// <param name="data">The 55 bytes of the tile.</param>
    /// <returns>The tile.</returns>
    internal static LifxTile Read(ReadOnlySpan<byte> data)
        => new(data[16],
               data[17],
               BinaryPrimitives.ReadSingleLittleEndian(data[8..]),
               BinaryPrimitives.ReadSingleLittleEndian(data[12..]),
               GetOrientation(BinaryPrimitives.ReadInt16LittleEndian(data), BinaryPrimitives.ReadInt16LittleEndian(data[2..]), BinaryPrimitives.ReadInt16LittleEndian(data[4..])),
               data[18]);

    /// <summary>
    /// Gets the orientation of a tile from the measurement of its accelerometer, as described in the LAN protocol.
    /// </summary>
    /// <param name="x">The x-component of the measurement.</param>
    /// <param name="y">The y-component of the measurement.</param>
    /// <param name="z">The z-component of the measurement.</param>
    /// <returns>The orientation.</returns>
    internal static LifxTileOrientation GetOrientation(short x, short y, short z)
    {
        // All -1 is invalid data
        if ((x == -1) && (y == -1) && (z == -1)) return LifxTileOrientation.RightSideUp;

        int absX = Math.Abs((int)x);
        int absY = Math.Abs((int)y);
        int absZ = Math.Abs((int)z);

        if ((absX > absY) && (absX > absZ)) return x > 0 ? LifxTileOrientation.RotatedRight : LifxTileOrientation.RotatedLeft;
        if ((absZ > absX) && (absZ > absY)) return LifxTileOrientation.RightSideUp;

        return y > 0 ? LifxTileOrientation.UpsideDown : LifxTileOrientation.RightSideUp;
    }

    /// <summary>
    /// Gets the column and row a zone is seen at, with the orientation of the tile applied.
    /// </summary>
    /// <remarks>
    /// The LAN protocol turns the colors of a rotated tile so an image shows upright. Here it is the other way round, the zone is placed where it is.
    /// Only square tiles turn, the protocol describes no orientation for others.
    /// </remarks>
    /// <param name="zone">The zone of the tile.</param>
    /// <returns>The column and row.</returns>
    internal (int X, int Y) GetPosition(int zone)
    {
        int x = zone % Width;
        int y = zone / Width;
        if (Width != Height) return (x, y);

        int last = Width - 1;
        return Orientation switch
        {
            LifxTileOrientation.RotatedLeft => (y, last - x),
            LifxTileOrientation.RotatedRight => (last - y, x),
            LifxTileOrientation.UpsideDown => (last - x, last - y),
            _ => (x, y)
        };
    }

    /// <summary>
    /// Gets the locations of all zones of a chain of tiles, placed as set in the LIFX app.
    /// </summary>
    /// <param name="tiles">The tiles of the chain.</param>
    /// <returns>The locations of the zones, tile by tile, starting at 0.</returns>
    internal static Point[] GetLocations(ImmutableArray<LifxTile> tiles)
    {
        int count = 0;
        foreach (LifxTile tile in tiles)
            count += tile.ZoneCount;

        Point[] locations = new Point[count];
        float minX = float.MaxValue;
        float minY = float.MaxValue;

        int index = 0;
        foreach (LifxTile tile in tiles)
        {
            // The positions are in tile widths, the vertical one points upwards
            float tileWidth = tile.Width * ZONE_SIZE;
            float left = (SanitizePosition(tile.UserX) * tileWidth) - (tileWidth / 2);
            float top = (-SanitizePosition(tile.UserY) * tileWidth) - ((tile.Height * ZONE_SIZE) / 2);

            for (int zone = 0; zone < tile.ZoneCount; zone++)
            {
                (int x, int y) = tile.GetPosition(zone);
                Point location = new(left + (x * ZONE_SIZE), top + (y * ZONE_SIZE));
                locations[index++] = location;

                minX = Math.Min(minX, location.X);
                minY = Math.Min(minY, location.Y);
            }
        }

        for (int i = 0; i < locations.Length; i++)
            locations[i] = new Point(locations[i].X - minX, locations[i].Y - minY);

        return locations;
    }

    // Tiles that were never placed can report anything
    private static float SanitizePosition(float position) => float.IsFinite(position) ? Math.Clamp(position, -1000, 1000) : 0;

    #endregion
}

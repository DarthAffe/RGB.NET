using System.Collections.Immutable;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the zones of a LIFX-device as it reported them.
/// </summary>
/// <param name="Layout">The arrangement of the zones.</param>
/// <param name="ZoneCount">The number of zones.</param>
/// <param name="Tiles">The tiles of a device with <see cref="LifxZoneLayout.Matrix"/>, empty for the others.</param>
/// <param name="ProductId">The id of the product in the LIFX product registry, 0 if the device did not tell.</param>
internal sealed record LifxZones(LifxZoneLayout Layout, int ZoneCount, ImmutableArray<LifxTile> Tiles, int ProductId)
{
    #region Methods

    /// <summary>
    /// Checks whether the zones are driven the same way, so a queue built for one fits the other.
    /// </summary>
    /// <param name="other">The other zones.</param>
    /// <returns><c>true</c> if layout, number and tile sizes are the same; otherwise, <c>false</c>.</returns>
    internal bool IsDrivenLike(LifxZones other)
    {
        if ((Layout != other.Layout) || (ZoneCount != other.ZoneCount) || (Tiles.Length != other.Tiles.Length)) return false;

        for (int i = 0; i < Tiles.Length; i++)
            if ((Tiles[i].Width != other.Tiles[i].Width) || (Tiles[i].Height != other.Tiles[i].Height) || (Tiles[i].FrameBuffers != other.Tiles[i].FrameBuffers))
                return false;

        return true;
    }

    #endregion
}

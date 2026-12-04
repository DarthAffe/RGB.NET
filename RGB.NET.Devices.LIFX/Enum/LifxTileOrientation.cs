namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the orientations of a tile the LIFX LAN protocol tells apart.
/// </summary>
/// <remarks>
/// A tile lying face up or face down counts as right side up.
/// </remarks>
internal enum LifxTileOrientation
{
    RightSideUp,
    RotatedLeft,
    RotatedRight,
    UpsideDown
}

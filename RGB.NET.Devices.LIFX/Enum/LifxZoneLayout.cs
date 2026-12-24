namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Contains a list of the ways the zones of a LIFX-device are arranged.
/// </summary>
public enum LifxZoneLayout
{
    /// <summary>
    /// The device has one zone, like a bulb.
    /// </summary>
    SingleZone,

    /// <summary>
    /// The zones are in a line and are set one message per color, like the first LIFX Z.
    /// </summary>
    Linear,

    /// <summary>
    /// The zones are in a line and are set up to 82 per message, like a lightstrip or a beam.
    /// </summary>
    ExtendedLinear,

    /// <summary>
    /// The zones form a matrix on one or more tiles, like a tile, a candle or a ceiling.
    /// </summary>
    Matrix
}

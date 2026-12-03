// ReSharper disable InconsistentNaming

namespace RGB.NET.Core;

/// <summary>
/// Contains a list of available keyboard layout types.
/// </summary>
public enum KeyboardLayoutType
{
    /// <summary>
    /// The layout type is unknown.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The ANSI layout with a wide enter key, used mostly in North America.
    /// </summary>
    ANSI = 1,

    /// <summary>
    /// The ISO layout with a tall enter key and an additional key next to the left shift.
    /// </summary>
    /// <remarks>
    /// It is used mostly in Europe.
    /// </remarks>
    ISO = 2,

    /// <summary>
    /// The Japanese JIS layout.
    /// </summary>
    JIS = 3,

    /// <summary>
    /// The Brazilian ABNT layout.
    /// </summary>
    ABNT = 4,

    /// <summary>
    /// The Korean KS layout.
    /// </summary>
    KS = 5
}

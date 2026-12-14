// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

namespace RGB.NET.Devices.Wooting;

/// <summary>
/// Contains list of available physical layouts for Wooting keyboards.
/// </summary>
/// <remarks>
/// Shop states ANSI (US) and ISO (UK/German/Nodics) - https://wooting.store/collections/wooting-keyboards/products/wooting-two
/// </remarks>
public enum WootingLayoutType
{
    /// <summary>
    /// The layout is not known.
    /// </summary>
    Unknown = -1,

    /// <summary>
    /// ANSI (US).
    /// </summary>
    ANSI = 0,

    /// <summary>
    /// ISO (UK, German, Nordics …).
    /// </summary>
    ISO = 1,

    /// <summary>
    /// JIS (Japanese).
    /// </summary>
    JIS = 2,

    /// <summary>
    /// ANSI with a split spacebar.
    /// </summary>
    ANSI_SPLIT_SPACEBAR = 3,

    /// <summary>
    /// ISO with a split spacebar.
    /// </summary>
    ISO_SPLIT_SPACEBAR = 4,
}

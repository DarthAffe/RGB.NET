using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options of a single update of the <see cref="RGBSurface"/>.
/// </summary>
/// <remarks>
/// Bits 16 to 31 are free for app-defined flags. They are passed through to the update events.
/// </remarks>
[Flags]
public enum UpdateFlags
{
    /// <summary>
    /// A regular update.
    /// </summary>
    None = 0,

    /// <summary>
    /// Sends every LED, not only the changed ones.
    /// </summary>
    FlushLeds = 1 << 0,

    /// <summary>
    /// Skips rendering. The colors set before are committed as they are.
    /// </summary>
    SkipRender = 1 << 1,

    /// <summary>
    /// Skips committing the colors to the devices.
    /// </summary>
    SkipCommit = 1 << 2,

    /// <summary>
    /// Marks an update that only keeps the devices alive.
    /// </summary>
    Heartbeat = 1 << 3,
}

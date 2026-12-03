using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the timing of a frame of a <see cref="RGBSurface"/>.
/// </summary>
/// <param name="FrameNumber">The number of the frame, starting with 1.</param>
/// <param name="Delta">The time since the last frame. <see cref="TimeSpan.Zero"/> for the first frame.</param>
/// <param name="Total">The time since the first frame.</param>
public readonly record struct FrameTime(long FrameNumber, TimeSpan Delta, TimeSpan Total);
